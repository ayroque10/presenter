using System.Text;
using Microsoft.Data.Sqlite;
using WinUiStarter.Models;

namespace WinUiStarter.Services;

/// <summary>
/// SQLite repository for songs and their lyric sections.
/// </summary>
public sealed class SongsService
{
    private readonly string _dbPath;

    public SongsService()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinUiStarter");
        Directory.CreateDirectory(dir);
        _dbPath = Path.Combine(dir, "songs.db");

        EnsureSchemaAndSeed();
    }

    public IReadOnlyList<SongRecord> GetSongs(string? searchQuery = null)
    {
        var list = new List<SongRecord>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        var trimmed = searchQuery?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            cmd.CommandText =
                "SELECT id, title, author, output_mode, font_family, size_mode, custom_font_size, background_mode, background_color " +
                "FROM songs ORDER BY title COLLATE NOCASE;";
        }
        else
        {
            cmd.CommandText =
                "SELECT DISTINCT s.id, s.title, s.author, s.output_mode, s.font_family, s.size_mode, s.custom_font_size, s.background_mode, s.background_color " +
                "FROM songs s " +
                "LEFT JOIN song_sections sec ON sec.song_id = s.id " +
                "WHERE s.title LIKE $q OR s.author LIKE $q OR sec.lyrics LIKE $q " +
                "ORDER BY s.title COLLATE NOCASE;";
            cmd.Parameters.AddWithValue("$q", $"%{trimmed}%");
        }

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadSong(reader));
        }

        return list;
    }

    public IReadOnlyList<SongSection> GetSections(int songId)
    {
        var sections = new List<SongSection>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT id, song_id, sort_order, label, lyrics " +
            "FROM song_sections WHERE song_id = $songId ORDER BY sort_order;";
        cmd.Parameters.AddWithValue("$songId", songId);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            sections.Add(new SongSection(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.GetString(3),
                reader.GetString(4)));
        }

        return sections;
    }

    public int SaveSong(SongRecord song, IReadOnlyList<(string Label, string Lyrics)> sections)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        int songId = song.Id;
        if (songId <= 0)
        {
            using var insertCmd = conn.CreateCommand();
            insertCmd.Transaction = tx;
            insertCmd.CommandText =
                "INSERT INTO songs (title, author, output_mode, font_family, size_mode, custom_font_size, background_mode, background_color) " +
                "VALUES ($title, $author, $outputMode, $fontFamily, $sizeMode, $customFontSize, $bgMode, $bgColor); " +
                "SELECT last_insert_rowid();";
            BindSongParams(insertCmd, song);
            songId = Convert.ToInt32(insertCmd.ExecuteScalar());
        }
        else
        {
            using var updateCmd = conn.CreateCommand();
            updateCmd.Transaction = tx;
            updateCmd.CommandText =
                "UPDATE songs SET " +
                "title = $title, author = $author, output_mode = $outputMode, font_family = $fontFamily, " +
                "size_mode = $sizeMode, custom_font_size = $customFontSize, background_mode = $bgMode, background_color = $bgColor " +
                "WHERE id = $id;";
            updateCmd.Parameters.AddWithValue("$id", songId);
            BindSongParams(updateCmd, song);
            updateCmd.ExecuteNonQuery();

            using var delCmd = conn.CreateCommand();
            delCmd.Transaction = tx;
            delCmd.CommandText = "DELETE FROM song_sections WHERE song_id = $id;";
            delCmd.Parameters.AddWithValue("$id", songId);
            delCmd.ExecuteNonQuery();
        }

        for (var i = 0; i < sections.Count; i++)
        {
            using var secCmd = conn.CreateCommand();
            secCmd.Transaction = tx;
            secCmd.CommandText =
                "INSERT INTO song_sections (song_id, sort_order, label, lyrics) " +
                "VALUES ($songId, $sortOrder, $label, $lyrics);";
            secCmd.Parameters.AddWithValue("$songId", songId);
            secCmd.Parameters.AddWithValue("$sortOrder", i);
            secCmd.Parameters.AddWithValue("$label", sections[i].Label);
            secCmd.Parameters.AddWithValue("$lyrics", sections[i].Lyrics);
            secCmd.ExecuteNonQuery();
        }

        tx.Commit();
        return songId;
    }

    public void DeleteSong(int songId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM song_sections WHERE song_id = $id; DELETE FROM songs WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", songId);
        cmd.ExecuteNonQuery();
    }

    public static IReadOnlyList<(string Label, string Lyrics)> ParseSectionsFromText(string rawText)
    {
        // WinUI 3 TextBox uses '\r' line endings; normalize \r\n and \r to \n
        var normalized = (rawText ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Trim();

        if (string.IsNullOrEmpty(normalized))
        {
            return [];
        }

        var result = new List<(string Label, string Lyrics)>();
        var currentLines = new List<string>();
        string? currentLabel = null;
        var verseIndex = 1;

        void FlushCurrent()
        {
            if (currentLines.Count == 0)
            {
                currentLabel = null;
                return;
            }

            var lyrics = string.Join('\n', currentLines).Trim();
            if (!string.IsNullOrEmpty(lyrics))
            {
                var label = string.IsNullOrWhiteSpace(currentLabel)
                    ? $"Verse {verseIndex++}"
                    : currentLabel;
                result.Add((label, lyrics));
            }

            currentLines.Clear();
            currentLabel = null;
        }

        foreach (var rawLine in normalized.Split('\n'))
        {
            var trimmed = rawLine.Trim();

            // Blank line or explicit "---" divider splits sections
            if (string.IsNullOrEmpty(trimmed) || trimmed == "---")
            {
                FlushCurrent();
                continue;
            }

            // [Verse 1], [Chorus], [Bridge], etc. starts a new labeled section
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length > 2)
            {
                FlushCurrent();
                currentLabel = trimmed[1..^1].Trim();
                continue;
            }

            currentLines.Add(rawLine.TrimEnd());
        }

        FlushCurrent();
        return result;
    }

    public static string FormatSectionsToText(IReadOnlyList<SongSection> sections)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < sections.Count; i++)
        {
            if (i > 0)
            {
                sb.AppendLine();
                sb.AppendLine();
            }

            sb.Append('[').Append(sections[i].Label).AppendLine("]");
            sb.Append(sections[i].Lyrics);
        }

        return sb.ToString();
    }

    private void EnsureSchemaAndSeed()
    {
        using var conn = OpenConnection();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText =
                """
                CREATE TABLE IF NOT EXISTS songs (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    title TEXT NOT NULL,
                    author TEXT NOT NULL DEFAULT '',
                    output_mode TEXT NOT NULL DEFAULT 'Normal',
                    font_family TEXT NOT NULL DEFAULT 'Cambria',
                    size_mode TEXT NOT NULL DEFAULT 'Auto',
                    custom_font_size INTEGER NOT NULL DEFAULT 56,
                    background_mode TEXT NOT NULL DEFAULT 'None',
                    background_color TEXT NOT NULL DEFAULT '#000000'
                );

                CREATE TABLE IF NOT EXISTS song_sections (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    song_id INTEGER NOT NULL,
                    sort_order INTEGER NOT NULL,
                    label TEXT NOT NULL,
                    lyrics TEXT NOT NULL,
                    FOREIGN KEY (song_id) REFERENCES songs(id)
                );
                """;
            cmd.ExecuteNonQuery();
        }

        using var countCmd = conn.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(*) FROM songs;";
        var count = Convert.ToInt64(countCmd.ExecuteScalar());
        if (count == 0)
        {
            SeedDefaultHymns();
        }
    }

    private void SeedDefaultHymns()
    {
        SaveSong(
            new SongRecord(0, "Amazing Grace", "John Newton", "Normal", "Cambria", "Auto", 56, "None", "#000000"),
            [
                ("Verse 1", "Amazing grace! how sweet the sound,\nThat saved a wretch like me!\nI once was lost, but now am found,\nWas blind, but now I see."),
                ("Verse 2", "'Twas grace that taught my heart to fear,\nAnd grace my fears relieved;\nHow precious did that grace appear\nThe hour I first believed!"),
                ("Verse 3", "Through many dangers, toils, and snares,\nI have already come;\n'Tis grace hath brought me safe thus far,\nAnd grace will lead me home."),
                ("Verse 4", "When we've been there ten thousand years,\nBright shining as the sun,\nWe've no less days to sing God's praise\nThan when we first begun."),
            ]);

        SaveSong(
            new SongRecord(0, "It Is Well With My Soul", "Horatio Spafford", "Normal", "Cambria", "Auto", 56, "None", "#000000"),
            [
                ("Verse 1", "When peace, like a river, attendeth my way,\nWhen sorrows like sea billows roll;\nWhatever my lot, Thou hast taught me to say,\nIt is well, it is well with my soul."),
                ("Chorus", "It is well with my soul,\nIt is well, it is well with my soul."),
                ("Verse 2", "Though Satan should buffet, though trials should come,\nLet this blest assurance control,\nThat Christ hath regarded my helpless estate,\nAnd hath shed His own blood for my soul."),
            ]);

        SaveSong(
            new SongRecord(0, "Be Thou My Vision", "Traditional Irish", "LowerThird", "Cambria", "Auto", 56, "None", "#000000"),
            [
                ("Verse 1", "Be Thou my Vision, O Lord of my heart;\nNaught be all else to me, save that Thou art\nThou my best Thought, by day or by night,\nWaking or sleeping, Thy presence my light."),
                ("Verse 2", "Be Thou my Wisdom, and Thou my true Word;\nI ever with Thee and Thou with me, Lord;\nThou my great Father, I Thy true son;\nThou in me dwelling, and I with Thee one."),
            ]);
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection($"Data Source={_dbPath}");
        conn.Open();
        return conn;
    }

    private static SongRecord ReadSong(SqliteDataReader reader) =>
        new(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetInt32(6),
            reader.GetString(7),
            reader.GetString(8));

    private static void BindSongParams(SqliteCommand cmd, SongRecord song)
    {
        cmd.Parameters.AddWithValue("$title", song.Title);
        cmd.Parameters.AddWithValue("$author", song.Author);
        cmd.Parameters.AddWithValue("$outputMode", song.OutputMode);
        cmd.Parameters.AddWithValue("$fontFamily", song.FontFamily);
        cmd.Parameters.AddWithValue("$sizeMode", song.SizeMode);
        cmd.Parameters.AddWithValue("$customFontSize", song.CustomFontSize);
        cmd.Parameters.AddWithValue("$bgMode", song.BackgroundMode);
        cmd.Parameters.AddWithValue("$bgColor", song.BackgroundColor);
    }
}
