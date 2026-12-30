using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using WinUiStarter.Models;

namespace WinUiStarter.Services;

/// <summary>
/// Discovers and queries SQLite Bible translation databases.
/// </summary>
public sealed class BibleService : IDisposable
{
    private readonly ConcurrentDictionary<string, SqliteConnection> _connections = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, object> _dbLocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, IReadOnlyList<BibleBook>> _booksCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Code, int BookId), int> _chapterCountCache = new();
    private static readonly Regex ReferenceRegex = new(
        @"^(?<book>.+?)\s+(?<chapter>\d+)(?:[:\s]+(?<verse>\d+))?$",
        RegexOptions.Compiled);

    public static bool IsReferenceQuery(string query) => ReferenceRegex.IsMatch(query.Trim());

    private static readonly string[] SearchDirectories =
    [
        Path.Combine(AppContext.BaseDirectory, "Assets", "Bibles"),
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinUiStarter",
            "Bibles"),
    ];

    public IReadOnlyList<BibleTranslation> GetTranslations()
    {
        var results = new List<BibleTranslation>();
        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in SearchDirectories)
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(dir, "*.db")
                         .Concat(Directory.EnumerateFiles(dir, "*.sqlite")))
            {
                var translation = TryReadTranslationMetadata(file);
                if (translation is not null && seenCodes.Add(translation.Code))
                {
                    results.Add(translation);
                }
            }
        }

        return results
            .OrderBy(t => string.Equals(t.Code, "KJV", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(t => t.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<BibleBook> GetBooks(BibleTranslation translation)
    {
        return _booksCache.GetOrAdd(translation.DbPath, _ =>
        {
            var books = new List<BibleBook>();
            lock (GetLock(translation.DbPath))
            {
                var conn = GetOrOpenConnection(translation.DbPath);
                using var cmd = conn.CreateCommand();
                cmd.CommandText =
                    $"SELECT MIN(id) AS id, name FROM \"{translation.BooksTable}\" " +
                    "GROUP BY name ORDER BY MIN(id);";

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    books.Add(new BibleBook(reader.GetInt32(0), NormalizeBookName(reader.GetString(1))));
                }
            }

            return books;
        });
    }

    public int GetChapterCount(BibleTranslation translation, int bookId)
    {
        return _chapterCountCache.GetOrAdd((translation.DbPath, bookId), _ =>
        {
            lock (GetLock(translation.DbPath))
            {
                var conn = GetOrOpenConnection(translation.DbPath);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"SELECT COALESCE(MAX(chapter), 1) FROM \"{translation.VersesTable}\" WHERE book_id = $bookId;";
                cmd.Parameters.AddWithValue("$bookId", bookId);

                var scalar = cmd.ExecuteScalar();
                return scalar is long count && count > 0 ? (int)count : 1;
            }
        });
    }

    public IReadOnlyList<BibleVerse> GetChapterVerses(BibleTranslation translation, int bookId, int chapter)
    {
        var verses = new List<BibleVerse>();
        lock (GetLock(translation.DbPath))
        {
            var conn = GetOrOpenConnection(translation.DbPath);
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                $"SELECT book_id, chapter, verse, MIN(text) AS text FROM \"{translation.VersesTable}\" " +
                "WHERE book_id = $bookId AND chapter = $chapter " +
                "GROUP BY book_id, chapter, verse " +
                "ORDER BY verse;";
            cmd.Parameters.AddWithValue("$bookId", bookId);
            cmd.Parameters.AddWithValue("$chapter", chapter);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                verses.Add(new BibleVerse(
                    reader.GetInt32(0),
                    reader.GetInt32(1),
                    reader.GetInt32(2),
                    reader.GetString(3)));
            }
        }

        return verses;
    }

    public IReadOnlyList<BibleSearchResult> SearchVerses(BibleTranslation translation, string query, int limit = 100)
    {
        var trimmed = query.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return [];
        }

        var results = new List<BibleSearchResult>();
        lock (GetLock(translation.DbPath))
        {
            var conn = GetOrOpenConnection(translation.DbPath);
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                $"SELECT v.book_id, b.name, v.chapter, v.verse, MIN(v.text) AS text " +
                $"FROM \"{translation.VersesTable}\" v " +
                $"JOIN \"{translation.BooksTable}\" b ON b.id = v.book_id " +
                "WHERE v.text LIKE $pattern " +
                "GROUP BY v.book_id, b.name, v.chapter, v.verse " +
                "ORDER BY v.book_id, v.chapter, v.verse " +
                "LIMIT $limit;";
            cmd.Parameters.AddWithValue("$pattern", $"%{trimmed}%");
            cmd.Parameters.AddWithValue("$limit", limit);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                results.Add(new BibleSearchResult(
                    reader.GetInt32(0),
                    NormalizeBookName(reader.GetString(1)),
                    reader.GetInt32(2),
                    reader.GetInt32(3),
                    reader.GetString(4)));
            }
        }

        return results;
    }

    public IReadOnlyList<ScriptureSuggestion> GetSuggestions(
        BibleTranslation translation,
        IReadOnlyList<BibleBook> books,
        string query,
        int limit = 10)
    {
        var trimmed = query.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return [];
        }

        var suggestions = new List<ScriptureSuggestion>();

        // 1. Check for "Book Chapter" or "Book Chapter:Verse" or "Book Chapter Verse" reference pattern
        var match = ReferenceRegex.Match(trimmed);
        if (match.Success && int.TryParse(match.Groups["chapter"].Value, out var chapter) && chapter > 0)
        {
            var bookQuery = NormalizeBookName(match.Groups["book"].Value.Trim());
            int? verseNum = int.TryParse(match.Groups["verse"].Value, out var v) && v > 0 ? v : null;

            foreach (var book in books.Where(b => b.Name.Contains(bookQuery, StringComparison.OrdinalIgnoreCase)).Take(4))
            {
                if (verseNum.HasValue)
                {
                    var verseText = GetSingleVerseText(translation, book.Id, chapter, verseNum.Value);
                    if (verseText is not null)
                    {
                        suggestions.Add(new ScriptureSuggestion(
                            $"{book.Name} {chapter}:{verseNum.Value}",
                            Truncate(verseText, 85),
                            book.Id,
                            chapter,
                            verseNum.Value));
                    }
                }
                else
                {
                    var maxChapter = GetChapterCount(translation, book.Id);
                    if (chapter <= maxChapter)
                    {
                        suggestions.Add(new ScriptureSuggestion(
                            $"{book.Name} {chapter}",
                            "Go to chapter",
                            book.Id,
                            chapter,
                            null));
                    }
                }
            }
        }
        else
        {
            // 2. Match book names directly (e.g. "Exo", "Ps", "1 John")
            var normalizedQuery = NormalizeBookName(trimmed);
            foreach (var book in books.Where(b => b.Name.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase)).Take(4))
            {
                suggestions.Add(new ScriptureSuggestion(
                    $"{book.Name} 1",
                    "Go to book",
                    book.Id,
                    1,
                    null));
            }
        }

        // 3. Fill remaining slots with verse text matches
        var remaining = limit - suggestions.Count;
        if (remaining > 0 && trimmed.Length >= 2)
        {
            foreach (var hit in SearchVerses(translation, trimmed, remaining))
            {
                suggestions.Add(new ScriptureSuggestion(
                    hit.Reference,
                    Truncate(hit.Text, 85),
                    hit.BookId,
                    hit.Chapter,
                    hit.Verse));
            }
        }

        return suggestions;
    }

    private string? GetSingleVerseText(BibleTranslation translation, int bookId, int chapter, int verse)
    {
        lock (GetLock(translation.DbPath))
        {
            var conn = GetOrOpenConnection(translation.DbPath);
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                $"SELECT text FROM \"{translation.VersesTable}\" " +
                "WHERE book_id = $bookId AND chapter = $chapter AND verse = $verse LIMIT 1;";
            cmd.Parameters.AddWithValue("$bookId", bookId);
            cmd.Parameters.AddWithValue("$chapter", chapter);
            cmd.Parameters.AddWithValue("$verse", verse);

            return cmd.ExecuteScalar() as string;
        }
    }

    private object GetLock(string dbPath) => _dbLocks.GetOrAdd(dbPath, static _ => new object());

    private SqliteConnection GetOrOpenConnection(string dbPath)
    {
        return _connections.GetOrAdd(dbPath, static path => OpenReadOnly(path));
    }

    public void Dispose()
    {
        foreach (var conn in _connections.Values)
        {
            conn.Dispose();
        }

        _connections.Clear();
    }

    private static string NormalizeBookName(string name)
    {
        if (name.StartsWith("III ", StringComparison.OrdinalIgnoreCase))
        {
            return $"3 {name[4..]}";
        }

        if (name.StartsWith("II ", StringComparison.OrdinalIgnoreCase))
        {
            return $"2 {name[3..]}";
        }

        if (name.StartsWith("I ", StringComparison.OrdinalIgnoreCase))
        {
            return $"1 {name[2..]}";
        }

        return name;
    }

    private static string Truncate(string text, int maxLength)
    {
        return text.Length <= maxLength ? text : string.Concat(text.AsSpan(0, maxLength - 1), "…");
    }

    private static SqliteConnection OpenReadOnly(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadOnly,
        };
        var conn = new SqliteConnection(builder.ConnectionString);
        conn.Open();
        return conn;
    }

    private static BibleTranslation? TryReadTranslationMetadata(string dbPath)
    {
        try
        {
            using var conn = OpenReadOnly(dbPath);
            var tables = GetTableNames(conn);

            var booksTable = tables.FirstOrDefault(t => t.EndsWith("_books", StringComparison.OrdinalIgnoreCase))
                             ?? tables.FirstOrDefault(t => string.Equals(t, "books", StringComparison.OrdinalIgnoreCase));
            var versesTable = tables.FirstOrDefault(t => t.EndsWith("_verses", StringComparison.OrdinalIgnoreCase))
                              ?? tables.FirstOrDefault(t => string.Equals(t, "verses", StringComparison.OrdinalIgnoreCase));

            if (booksTable is null || versesTable is null)
            {
                return null;
            }

            var code = Path.GetFileNameWithoutExtension(dbPath).ToUpperInvariant();
            var title = string.Empty;
            var license = string.Empty;

            if (tables.Contains("translations", StringComparer.OrdinalIgnoreCase))
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT translation, title, license FROM translations LIMIT 1;";
                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    code = reader.IsDBNull(0) ? code : reader.GetString(0);
                    title = reader.IsDBNull(1) ? string.Empty : CleanTitle(reader.GetString(1), code);
                    license = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                }
            }

            return new BibleTranslation(code, title, license, dbPath, booksTable, versesTable);
        }
        catch
        {
            return null;
        }
    }

    private static List<string> GetTableNames(SqliteConnection conn)
    {
        var tables = new List<string>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table';";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    private static string CleanTitle(string rawTitle, string code)
    {
        var cleaned = rawTitle.Trim().TrimStart('#').Trim();
        var prefix = $"{code}:";
        if (cleaned.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[prefix.Length..].Trim();
        }

        return cleaned;
    }
}
