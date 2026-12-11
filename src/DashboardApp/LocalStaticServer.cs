using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LhmDashboard.App
{
    public sealed class LocalStaticServer : IDisposable
    {
        private readonly string _rootDir;
        private readonly Func<string> _getEndpointUrl;
        private HttpListener _listener;
        private CancellationTokenSource _cts;
        private Task _loopTask;

        public int Port { get; private set; }
        public string BaseUrl { get { return "http://127.0.0.1:" + Port; } }

        public LocalStaticServer(string rootDir, Func<string> getEndpointUrl)
        {
            _rootDir = rootDir;
            _getEndpointUrl = getEndpointUrl;
        }

        public void Start()
        {
            if (_listener != null) return;

            for (int attempt = 0; attempt < 5; attempt++)
            {
                int candidate = GetEphemeralLoopbackPort();
                var listener = new HttpListener { IgnoreWriteExceptions = true };
                listener.Prefixes.Add("http://127.0.0.1:" + candidate + "/");
                try
                {
                    listener.Start();
                    _listener = listener;
                    Port = candidate;
                    break;
                }
                catch
                {
                    try { listener.Close(); } catch { }
                }
            }

            if (_listener == null)
                throw new InvalidOperationException("Could not bind a local loopback port for the dashboard UI.");

            _cts = new CancellationTokenSource();
            _loopTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
        }

        private static int GetEphemeralLoopbackPort()
        {
            var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            tcp.Stop();
            return port;
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (_listener != null && _listener.IsListening && !ct.IsCancellationRequested)
            {
                try
                {
                    HttpListenerContext ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                    Task ignored = Task.Run(() => HandleRequestAsync(ctx), ct);
                }
                catch (ObjectDisposedException) { break; }
                catch (HttpListenerException) { break; }
                catch (OperationCanceledException) { break; }
                catch { }
            }
        }

        private static string PrefsFilePath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RigPulse");
                return Path.Combine(dir, "dashboard-prefs.json");
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext ctx)
        {
            try
            {
                string rawPath = ctx.Request.Url != null ? ctx.Request.Url.AbsolutePath : "/";
                string relPath = rawPath.TrimStart('/');
                if (string.IsNullOrEmpty(relPath))
                    relPath = "dashboard.html";

                ctx.Response.AddHeader("Cache-Control", "no-store, no-cache, must-revalidate");

                if (string.Equals(relPath, "api/prefs", StringComparison.OrdinalIgnoreCase))
                {
                    await HandlePrefsRequestAsync(ctx).ConfigureAwait(false);
                    return;
                }

                if (string.Equals(relPath, "config.js", StringComparison.OrdinalIgnoreCase))
                {
                    string endpoint = _getEndpointUrl() ?? "http://127.0.0.1:8085";
                    string js = "window.LHM_DEFAULT_SRC = \"" + endpoint.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\";\r\n";
                    byte[] bytes = Encoding.UTF8.GetBytes(js);
                    ctx.Response.ContentType = "application/javascript; charset=utf-8";
                    ctx.Response.ContentLength64 = bytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                    ctx.Response.OutputStream.Close();
                    return;
                }

                string safeRel = relPath.Replace('/', Path.DirectorySeparatorChar);
                string fullPath = Path.GetFullPath(Path.Combine(_rootDir, safeRel));
                string rootFull = Path.GetFullPath(_rootDir);

                if (!fullPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                    return;
                }

                byte[] fileBytes = File.ReadAllBytes(fullPath);
                ctx.Response.ContentType = GetContentType(Path.GetExtension(fullPath));
                ctx.Response.ContentLength64 = fileBytes.Length;
                await ctx.Response.OutputStream.WriteAsync(fileBytes, 0, fileBytes.Length).ConfigureAwait(false);
                ctx.Response.OutputStream.Close();
            }
            catch
            {
                try { ctx.Response.Abort(); } catch { }
            }
        }

        private async Task HandlePrefsRequestAsync(HttpListenerContext ctx)
        {
            string path = PrefsFilePath;
            if (string.Equals(ctx.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
            {
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                {
                    string body = await reader.ReadToEndAsync().ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(body)) body = "{}";
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, body, new UTF8Encoding(false));
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                }
                byte[] ok = Encoding.UTF8.GetBytes("{\"ok\":true}");
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.ContentLength64 = ok.Length;
                await ctx.Response.OutputStream.WriteAsync(ok, 0, ok.Length).ConfigureAwait(false);
                ctx.Response.OutputStream.Close();
                return;
            }

            string json = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "{}";
            if (string.IsNullOrWhiteSpace(json)) json = "{}";
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.ContentLength64 = bytes.Length;
            await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            ctx.Response.OutputStream.Close();
        }

        private static string GetContentType(string ext)
        {
            switch ((ext ?? "").ToLowerInvariant())
            {
                case ".html":
                case ".htm": return "text/html; charset=utf-8";
                case ".js": return "application/javascript; charset=utf-8";
                case ".css": return "text/css; charset=utf-8";
                case ".json": return "application/json; charset=utf-8";
                case ".svg": return "image/svg+xml";
                case ".png": return "image/png";
                case ".ico": return "image/x-icon";
                default: return "application/octet-stream";
            }
        }

        public void Dispose()
        {
            try
            {
                if (_cts != null) _cts.Cancel();
                if (_listener != null)
                {
                    _listener.Stop();
                    _listener.Close();
                }
            }
            catch { }
        }
    }
}
