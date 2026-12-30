using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace WinUiStarter.Services;

/// <summary>
/// Lightweight local-network HTTP and SSE server for the /output/scripture display route.
/// </summary>
public sealed class ScriptureHttpService : IDisposable
{
    private readonly ScriptureOutputService _outputService;
    private readonly SongOutputService _songOutputService;
    private readonly ConcurrentDictionary<Guid, StreamWriter> _sseClients = new();
    private readonly ConcurrentDictionary<Guid, StreamWriter> _songSseClients = new();
    private readonly CancellationTokenSource _cts = new();
    private TcpListener? _listener;
    private Task? _acceptTask;

    public ScriptureHttpService(ScriptureOutputService outputService, SongOutputService songOutputService)
    {
        _outputService = outputService;
        _songOutputService = songOutputService;
        _outputService.StateChanged += OnStateChanged;
        _songOutputService.StateChanged += OnSongStateChanged;
    }

    public int Port { get; private set; } = 5050;

    public string GetNetworkScriptureUrl()
    {
        var ip = GetPreferredLanIPv4() ?? "127.0.0.1";
        return $"http://{ip}:{Port}/output/scripture";
    }

    public string GetNetworkSongsUrl()
    {
        var ip = GetPreferredLanIPv4() ?? "127.0.0.1";
        return $"http://{ip}:{Port}/output/songs";
    }

    public void Start()
    {
        if (_listener is not null)
        {
            return;
        }

        for (var candidate = 5050; candidate <= 5060; candidate++)
        {
            try
            {
                var listener = new TcpListener(IPAddress.Any, candidate);
                listener.Start();
                _listener = listener;
                Port = candidate;
                break;
            }
            catch (SocketException)
            {
                if (candidate == 5060)
                {
                    throw;
                }
            }
        }

        _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener is not null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(token);
                _ = Task.Run(() => HandleClientAsync(client, token), token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch
            {
                // Ignore transient accept errors
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        using (client)
        {
            client.NoDelay = true;
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);

            var requestLine = await reader.ReadLineAsync(token);
            if (string.IsNullOrWhiteSpace(requestLine))
            {
                return;
            }

            // Read headers (capture Range if present)
            string? rangeHeader = null;
            while (true)
            {
                var line = await reader.ReadLineAsync(token);
                if (string.IsNullOrEmpty(line))
                {
                    break;
                }

                if (line.StartsWith("Range:", StringComparison.OrdinalIgnoreCase))
                {
                    rangeHeader = line["Range:".Length..].Trim();
                }
            }

            var parts = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                await WriteResponseAsync(stream, "400 Bad Request", "text/plain; charset=utf-8", "Bad Request", token);
                return;
            }

            var path = parts[1].Split('?', 2)[0].TrimEnd('/');
            if (string.IsNullOrEmpty(path))
            {
                path = "/";
            }

            if (string.Equals(path, "/output/scripture", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, "/", StringComparison.OrdinalIgnoreCase))
            {
                await WriteResponseAsync(stream, "200 OK", "text/html; charset=utf-8", ScriptureHtmlPage, token);
            }
            else if (string.Equals(path, "/api/scripture/state", StringComparison.OrdinalIgnoreCase))
            {
                var json = _outputService.GetSnapshotJson();
                await WriteResponseAsync(stream, "200 OK", "application/json; charset=utf-8", json, token);
            }
            else if (string.Equals(path, "/api/scripture/media", StringComparison.OrdinalIgnoreCase))
            {
                await WriteMediaResponseAsync(stream, rangeHeader, token);
            }
            else if (string.Equals(path, "/api/scripture/stream", StringComparison.OrdinalIgnoreCase))
            {
                await HandleSseClientAsync(stream, _sseClients, _outputService.GetSnapshotJson, token);
            }
            else if (string.Equals(path, "/output/songs", StringComparison.OrdinalIgnoreCase))
            {
                await WriteResponseAsync(stream, "200 OK", "text/html; charset=utf-8", SongsHtmlPage, token);
            }
            else if (string.Equals(path, "/api/songs/state", StringComparison.OrdinalIgnoreCase))
            {
                var json = _songOutputService.GetSnapshotJson();
                await WriteResponseAsync(stream, "200 OK", "application/json; charset=utf-8", json, token);
            }
            else if (string.Equals(path, "/api/songs/stream", StringComparison.OrdinalIgnoreCase))
            {
                await HandleSseClientAsync(stream, _songSseClients, _songOutputService.GetSnapshotJson, token);
            }
            else
            {
                await WriteResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "Not Found", token);
            }
        }
    }

    private static async Task HandleSseClientAsync(
        NetworkStream stream,
        ConcurrentDictionary<Guid, StreamWriter> clients,
        Func<string> getInitialJson,
        CancellationToken token)
    {
        var clientId = Guid.NewGuid();
        var writer = new StreamWriter(stream, new UTF8Encoding(false), bufferSize: 4096, leaveOpen: true)
        {
            AutoFlush = true,
        };

        await writer.WriteAsync(
            "HTTP/1.1 200 OK\r\n" +
            "Content-Type: text/event-stream; charset=utf-8\r\n" +
            "Cache-Control: no-cache\r\n" +
            "Connection: keep-alive\r\n" +
            "Access-Control-Allow-Origin: *\r\n\r\n");

        var initialJson = getInitialJson();
        await writer.WriteAsync($"data: {initialJson}\n\n");

        clients[clientId] = writer;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(15), token);
                await writer.WriteAsync(": keepalive\n\n");
            }
        }
        catch
        {
            // Client disconnected or server shutting down
        }
        finally
        {
            clients.TryRemove(clientId, out _);
            await writer.DisposeAsync();
        }
    }

    private void OnStateChanged(ScriptureOutputState state) => BroadcastSse(_sseClients, state);

    private void OnSongStateChanged(SongOutputState state) => BroadcastSse(_songSseClients, state);

    private static void BroadcastSse<T>(ConcurrentDictionary<Guid, StreamWriter> clients, T state)
    {
        var json = JsonSerializer.Serialize(state, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        var payload = $"data: {json}\n\n";

        foreach (var (id, writer) in clients)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await writer.WriteAsync(payload);
                }
                catch
                {
                    clients.TryRemove(id, out _);
                }
            });
        }
    }

    private async Task WriteMediaResponseAsync(NetworkStream stream, string? rangeHeader, CancellationToken token)
    {
        var (filePath, mimeType) = _outputService.GetMediaFile();
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            await WriteResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "No media configured", token);
            return;
        }

        await using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var totalLength = fileStream.Length;

        long start = 0;
        long end = totalLength - 1;
        var isPartial = false;

        if (!string.IsNullOrEmpty(rangeHeader) &&
            rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            var rangeSpec = rangeHeader["bytes=".Length..].Split(',')[0].Trim();
            var bounds = rangeSpec.Split('-', 2);
            if (bounds.Length == 2 && long.TryParse(bounds[0], out var parsedStart))
            {
                start = Math.Clamp(parsedStart, 0, Math.Max(0, totalLength - 1));
                if (long.TryParse(bounds[1], out var parsedEnd))
                {
                    end = Math.Clamp(parsedEnd, start, Math.Max(0, totalLength - 1));
                }

                isPartial = true;
            }
        }

        var contentLength = Math.Max(0, end - start + 1);
        var sb = new StringBuilder();
        sb.Append(isPartial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
        sb.Append($"Content-Type: {mimeType}\r\n");
        sb.Append($"Content-Length: {contentLength}\r\n");
        sb.Append("Accept-Ranges: bytes\r\n");
        if (isPartial)
        {
            sb.Append($"Content-Range: bytes {start}-{end}/{totalLength}\r\n");
        }
        sb.Append("Cache-Control: no-store\r\n");
        sb.Append("Access-Control-Allow-Origin: *\r\n");
        sb.Append("Connection: close\r\n\r\n");

        var headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
        await stream.WriteAsync(headerBytes, token);

        fileStream.Seek(start, SeekOrigin.Begin);
        var buffer = new byte[65536];
        var remaining = contentLength;
        while (remaining > 0)
        {
            var toRead = (int)Math.Min(buffer.Length, remaining);
            var read = await fileStream.ReadAsync(buffer.AsMemory(0, toRead), token);
            if (read <= 0)
            {
                break;
            }

            await stream.WriteAsync(buffer.AsMemory(0, read), token);
            remaining -= read;
        }

        await stream.FlushAsync(token);
    }

    private static async Task WriteResponseAsync(
        NetworkStream stream,
        string status,
        string contentType,
        string body,
        CancellationToken token)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var headers =
            $"HTTP/1.1 {status}\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Cache-Control: no-store\r\n" +
            "Access-Control-Allow-Origin: *\r\n" +
            "Connection: close\r\n\r\n";

        var headerBytes = Encoding.ASCII.GetBytes(headers);
        await stream.WriteAsync(headerBytes, token);
        await stream.WriteAsync(bodyBytes, token);
        await stream.FlushAsync(token);
    }

    private static string? GetPreferredLanIPv4()
    {
        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni =>
                ni.OperationalStatus == OperationalStatus.Up &&
                ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                !IsVirtualAdapter(ni.Name, ni.Description))
            .SelectMany(ni =>
            {
                var props = ni.GetIPProperties();
                var hasGateway = props.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(g.Address) &&
                    !g.Address.Equals(IPAddress.Any));

                return props.UnicastAddresses
                    .Where(ua =>
                        ua.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(ua.Address) &&
                        !IsLinkLocal169(ua.Address))
                    .Select(ua => new
                    {
                        Ip = ua.Address.ToString(),
                        HasGateway = hasGateway,
                        IsPhysical = ni.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet,
                    });
            })
            .OrderByDescending(x => x.HasGateway)
            .ThenByDescending(x => x.IsPhysical)
            .Select(x => x.Ip)
            .ToList();

        return candidates.FirstOrDefault();
    }

    private static bool IsVirtualAdapter(string name, string description)
    {
        var combined = $"{name} {description}";
        return combined.Contains("vEthernet", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("WSL", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("Docker", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("Tailscale", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("ZeroTier", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLinkLocal169(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254;
    }

    public void Dispose()
    {
        _outputService.StateChanged -= OnStateChanged;
        _songOutputService.StateChanged -= OnSongStateChanged;
        _cts.Cancel();
        _listener?.Stop();
        _cts.Dispose();
    }

    private const string ScriptureHtmlPage = """
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0, viewport-fit=cover" />
  <title>Scripture Output</title>
  <style>
    :root {
      --fg: #ffffff;
      --scripture-font: Cambria, Georgia, "Times New Roman", serif;
    }

    *, *::before, *::after {
      box-sizing: border-box;
      margin: 0;
      padding: 0;
    }

    html, body {
      width: 100%;
      height: 100dvh;
      overflow: hidden;
      background: transparent;
      color: var(--fg);
      font-family: system-ui, -apple-system, "Segoe UI", sans-serif;
      -webkit-font-smoothing: antialiased;
    }

    .bg-media {
      position: fixed;
      inset: 0;
      width: 100%;
      height: 100%;
      object-fit: cover;
      z-index: 0;
      pointer-events: none;
    }

    .stage {
      position: relative;
      z-index: 1;
      width: 100%;
      height: 100dvh;
      display: grid;
      grid-template-rows: 1fr auto;
      place-items: center;
      padding: clamp(20px, 4.5vw, 72px) clamp(24px, 6vw, 110px);
      gap: clamp(16px, 2.5vh, 36px);
    }

    .verse-box {
      width: 100%;
      height: 100%;
      max-width: 1680px;
      display: flex;
      align-items: center;
      justify-content: center;
      overflow: hidden;
      text-align: center;
    }

    .verse-text {
      font-family: var(--scripture-font);
      font-weight: 500;
      line-height: 1.32;
      letter-spacing: -0.01em;
      text-wrap: balance;
      color: #ffffff;
      text-shadow: 0 2px 16px rgba(0, 0, 0, 0.55);
    }

    .meta {
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 12px;
      flex-wrap: wrap;
      padding-bottom: env(safe-area-inset-bottom, 0px);
    }

    .reference {
      font-family: var(--scripture-font);
      font-size: clamp(28px, 3.6vw, 64px);
      font-weight: 700;
      color: #ffffff;
      letter-spacing: 0.02em;
      text-shadow: 0 2px 12px rgba(0, 0, 0, 0.55);
    }

    .translation-badge {
      font-family: var(--scripture-font);
      font-size: clamp(22px, 2.6vw, 48px);
      font-weight: 700;
      letter-spacing: 0.06em;
      color: #ffffff;
      text-shadow: 0 2px 10px rgba(0, 0, 0, 0.55);
    }
  </style>
</head>
<body>
  <img id="bgImage" class="bg-media" alt="" hidden />
  <video id="bgVideo" class="bg-media" autoplay loop muted playsinline hidden></video>

  <main class="stage">
    <div class="verse-box" id="verseBox">
      <p class="verse-text" id="verseText"></p>
    </div>
    <footer class="meta">
      <span class="reference" id="referenceText"></span>
      <span class="translation-badge" id="translationText"></span>
    </footer>
  </main>

  <script>
    const verseBox = document.getElementById('verseBox');
    const verseText = document.getElementById('verseText');
    const referenceText = document.getElementById('referenceText');
    const translationText = document.getElementById('translationText');
    const bgImage = document.getElementById('bgImage');
    const bgVideo = document.getElementById('bgVideo');

    let currentMediaUrl = '';
    let currentState = {
      reference: '',
      text: '',
      translation: '',
      fontFamily: 'Cambria',
      sizeMode: 'Auto',
      customFontSize: 56,
      backgroundMode: 'None',
      backgroundColor: '#000000',
      mediaUrl: ''
    };

    function applyFont(fontName) {
      const safe = fontName && fontName.trim() ? fontName.trim() : 'Cambria';
      document.documentElement.style.setProperty(
        '--scripture-font',
        `"${safe}", Georgia, "Times New Roman", serif`
      );
    }

    function applyBackground(state) {
      const mode = state.backgroundMode || 'None';

      if (mode === 'Color') {
        document.documentElement.style.background = state.backgroundColor || '#000000';
        document.body.style.background = state.backgroundColor || '#000000';
        bgImage.hidden = true;
        bgVideo.hidden = true;
        bgVideo.pause();
        return;
      }

      if (mode === 'Image' && state.mediaUrl) {
        document.documentElement.style.background = '#000000';
        document.body.style.background = '#000000';
        bgVideo.hidden = true;
        bgVideo.pause();
        if (currentMediaUrl !== state.mediaUrl) {
          currentMediaUrl = state.mediaUrl;
          bgImage.src = state.mediaUrl;
        }
        bgImage.hidden = false;
        return;
      }

      if (mode === 'Video' && state.mediaUrl) {
        document.documentElement.style.background = '#000000';
        document.body.style.background = '#000000';
        bgImage.hidden = true;
        if (currentMediaUrl !== state.mediaUrl) {
          currentMediaUrl = state.mediaUrl;
          bgVideo.src = state.mediaUrl;
          bgVideo.load();
        }
        bgVideo.hidden = false;
        bgVideo.play().catch(() => {});
        return;
      }

      // Default: None (transparent, no background)
      document.documentElement.style.background = 'transparent';
      document.body.style.background = 'transparent';
      bgImage.hidden = true;
      bgVideo.hidden = true;
      bgVideo.pause();
    }

    function fitTypography() {
      if (currentState.sizeMode === 'Custom') {
        const px = Number(currentState.customFontSize) || 56;
        const scaled = `clamp(${Math.max(18, Math.round(px * 0.45))}px, ${(px / 19.2).toFixed(2)}vw, ${px}px)`;
        verseText.style.fontSize = scaled;
        return;
      }

      const maxH = verseBox.clientHeight;
      const maxW = verseBox.clientWidth;
      if (maxH <= 0 || maxW <= 0) return;

      let low = 20;
      let high = Math.min(150, Math.max(44, Math.floor(Math.min(maxW, maxH) * 0.22)));
      let best = low;

      while (low <= high) {
        const mid = Math.floor((low + high) / 2);
        verseText.style.fontSize = `${mid}px`;
        if (verseText.scrollHeight <= maxH && verseText.scrollWidth <= maxW) {
          best = mid;
          low = mid + 1;
        } else {
          high = mid - 1;
        }
      }

      verseText.style.fontSize = `${best}px`;
    }

    function renderState(state) {
      currentState = state;
      verseText.textContent = state.text || '';
      referenceText.textContent = state.reference || '';
      translationText.textContent = state.translation || '';
      applyFont(state.fontFamily);
      applyBackground(state);
      requestAnimationFrame(fitTypography);
    }

    async function loadInitial() {
      try {
        const res = await fetch('/api/scripture/state', { cache: 'no-store' });
        if (res.ok) {
          renderState(await res.json());
        }
      } catch (_) {}
    }

    function connectStream() {
      const es = new EventSource('/api/scripture/stream');
      es.onmessage = (event) => {
        try {
          renderState(JSON.parse(event.data));
        } catch (_) {}
      };
      es.onerror = () => {
        es.close();
        setTimeout(connectStream, 2000);
      };
    }

    const ro = new ResizeObserver(() => fitTypography());
    ro.observe(verseBox);

    loadInitial();
    connectStream();
  </script>
</body>
</html>
""";

    private const string SongsHtmlPage = """
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0, viewport-fit=cover" />
  <title>Songs Output</title>
  <style>
    :root {
      --song-font: Cambria, Georgia, "Times New Roman", serif;
    }

    *, *::before, *::after {
      box-sizing: border-box;
      margin: 0;
      padding: 0;
    }

    html, body {
      width: 100%;
      height: 100dvh;
      overflow: hidden;
      background: transparent;
      color: #ffffff;
      font-family: system-ui, -apple-system, "Segoe UI", sans-serif;
      -webkit-font-smoothing: antialiased;
    }

    /* Normal full-screen mode */
    .stage-normal {
      width: 100%;
      height: 100dvh;
      display: flex;
      align-items: center;
      justify-content: center;
      padding: clamp(24px, 5vw, 80px) clamp(24px, 6vw, 120px);
      text-align: center;
    }

    .lyrics-normal {
      font-family: var(--song-font);
      font-weight: 600;
      line-height: 1.35;
      color: #ffffff;
      white-space: pre-line;
      text-wrap: balance;
      text-shadow: 0 2px 18px rgba(0, 0, 0, 0.6);
    }

    /* Lower-third transparent overlay mode (static, text-only, edge-to-edge) */
    .stage-lower {
      position: fixed;
      inset: 0;
      display: flex;
      align-items: flex-end;
      justify-content: center;
      padding: 0 24px clamp(20px, 4vh, 48px);
      pointer-events: none;
    }

    .lower-band {
      width: 100%;
      max-width: 100%;
      padding: 0;
      background: transparent;
      text-align: center;
    }

    .lower-band:empty {
      display: none;
    }

    .lyrics-lower {
      width: 100%;
      font-family: var(--song-font);
      font-size: clamp(20px, 2.5vw, 46px);
      font-weight: 600;
      line-height: 1.3;
      color: #ffffff;
      white-space: normal;
      text-align: center;
      overflow-wrap: break-word;
      text-shadow: 0 2px 14px rgba(0, 0, 0, 0.85), 0 0 4px rgba(0, 0, 0, 0.9);
    }

    [hidden] {
      display: none !important;
    }
  </style>
</head>
<body>
  <main class="stage-normal" id="normalStage">
    <p class="lyrics-normal" id="normalLyrics"></p>
  </main>

  <main class="stage-lower" id="lowerStage" hidden>
    <div class="lower-band" id="lowerBand">
      <p class="lyrics-lower" id="lowerLyrics"></p>
    </div>
  </main>

  <script>
    const normalStage = document.getElementById('normalStage');
    const normalLyrics = document.getElementById('normalLyrics');
    const lowerStage = document.getElementById('lowerStage');
    const lowerBand = document.getElementById('lowerBand');
    const lowerLyrics = document.getElementById('lowerLyrics');

    let currentState = {
      songTitle: '',
      sectionLabel: '',
      lyrics: '',
      outputMode: 'Normal',
      fontFamily: 'Cambria',
      sizeMode: 'Auto',
      customFontSize: 56,
      backgroundMode: 'None',
      backgroundColor: '#000000'
    };

    function applyFont(fontName) {
      const safe = fontName && fontName.trim() ? fontName.trim() : 'Cambria';
      document.documentElement.style.setProperty(
        '--song-font',
        `"${safe}", Georgia, "Times New Roman", serif`
      );
    }

    function fitNormalTypography() {
      if (currentState.outputMode === 'LowerThird') return;
      if (currentState.sizeMode === 'Custom') {
        const px = Number(currentState.customFontSize) || 56;
        normalLyrics.style.fontSize = `clamp(${Math.max(18, Math.round(px * 0.45))}px, ${(px / 19.2).toFixed(2)}vw, ${px}px)`;
        return;
      }

      const maxH = normalStage.clientHeight - 40;
      const maxW = normalStage.clientWidth - 40;
      if (maxH <= 0 || maxW <= 0) return;

      let low = 20;
      let high = Math.min(130, Math.max(44, Math.floor(Math.min(maxW, maxH) * 0.2)));
      let best = low;

      while (low <= high) {
        const mid = Math.floor((low + high) / 2);
        normalLyrics.style.fontSize = `${mid}px`;
        if (normalLyrics.scrollHeight <= maxH && normalLyrics.scrollWidth <= maxW) {
          best = mid;
          low = mid + 1;
        } else {
          high = mid - 1;
        }
      }

      normalLyrics.style.fontSize = `${best}px`;
    }

    function renderState(state) {
      currentState = state;
      applyFont(state.fontFamily);

      const lyrics = state.lyrics || '';
      const isLower = state.outputMode === 'LowerThird';

      if (isLower) {
        document.documentElement.style.background = 'transparent';
        document.body.style.background = 'transparent';
        normalStage.hidden = true;
        lowerStage.hidden = false;
        const singleLineFlow = lyrics.replace(/\s*\r?\n\s*/g, ' ').trim();
        lowerLyrics.textContent = singleLineFlow;
        lowerBand.style.display = singleLineFlow ? 'block' : 'none';
      } else {
        const bg = state.backgroundMode === 'Color' ? (state.backgroundColor || '#000000') : 'transparent';
        document.documentElement.style.background = bg;
        document.body.style.background = bg;
        lowerStage.hidden = true;
        normalStage.hidden = false;
        normalLyrics.textContent = lyrics;
        requestAnimationFrame(fitNormalTypography);
      }
    }

    async function loadInitial() {
      try {
        const res = await fetch('/api/songs/state', { cache: 'no-store' });
        if (res.ok) renderState(await res.json());
      } catch (_) {}
    }

    function connectStream() {
      const es = new EventSource('/api/songs/stream');
      es.onmessage = (event) => {
        try { renderState(JSON.parse(event.data)); } catch (_) {}
      };
      es.onerror = () => {
        es.close();
        setTimeout(connectStream, 2000);
      };
    }

    new ResizeObserver(() => fitNormalTypography()).observe(normalStage);
    loadInitial();
    connectStream();
  </script>
</body>
</html>
""";
}
