using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Obedy
{
    public class CloseRequest
    {
        public string pin = "";
        public bool closed;
    }

    public class HttpRequestData
    {
        public string Method = "";
        public string Path = "";
        public string RawUrl = "";
        public Dictionary<string, string> Query = new Dictionary<string, string>();
        public string Body = "";
    }

    public class HttpResponse
    {
        public int Status = 200;
        public string ContentType = "text/plain; charset=utf-8";
        public byte[] Body = new byte[0];
    }

    public class HttpServer
    {
        private readonly AppContext _ctx;
        private TcpListener _listener;
        private volatile bool _running;
        private Thread _acceptThread;

        public HttpServer(AppContext ctx)
        {
            _ctx = ctx;
        }

        public bool Start(out string error)
        {
            error = "";
            try
            {
                _listener = new TcpListener(IPAddress.Any, _ctx.Config.port);
                _listener.Start();
                _running = true;
                _acceptThread = new Thread(AcceptLoop);
                _acceptThread.IsBackground = true;
                _acceptThread.Start();
                _ctx.Log("Сервер запущен, порт " + _ctx.Config.port);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                _ctx.Log("Ошибка запуска сервера: " + ex);
                return false;
            }
        }

        public void Stop()
        {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
            _ctx.Log("Сервер остановлен");
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(new WaitCallback(Handle), client);
                }
                catch (Exception ex)
                {
                    if (!_running) break;
                    _ctx.Log("Accept: " + ex.Message);
                    Thread.Sleep(100);
                }
            }
        }

        private void Handle(object state)
        {
            TcpClient client = (TcpClient)state;
            try
            {
                client.ReceiveTimeout = 8000;
                client.SendTimeout = 8000;
                using (NetworkStream stream = client.GetStream())
                {
                    HttpRequestData req = ReadRequest(stream);
                    if (req == null) return;
                    HttpResponse resp;
                    try
                    {
                        resp = Dispatch(req);
                    }
                    catch (Exception ex)
                    {
                        _ctx.Log("Dispatch: " + ex);
                        resp = ErrorResponse(500, "Ошибка сервера");
                    }
                    WriteResponse(stream, resp);
                }
            }
            catch (Exception ex)
            {
                _ctx.Log("Handle: " + ex.Message);
            }
            finally
            {
                try { client.Close(); } catch { }
            }
        }

        private HttpRequestData ReadRequest(Stream stream)
        {
            byte[] buf = new byte[8192];
            MemoryStream ms = new MemoryStream();
            byte[] headerSep = new byte[] { 13, 10, 13, 10 };
            int headerEnd = -1;
            int contentLength = 0;
            string head = "";

            while (true)
            {
                int n = stream.Read(buf, 0, buf.Length);
                if (n <= 0) break;
                ms.Write(buf, 0, n);
                byte[] data = ms.ToArray();
                if (headerEnd < 0)
                {
                    headerEnd = IndexOf(data, headerSep, 0);
                    if (headerEnd >= 0)
                    {
                        head = Encoding.ASCII.GetString(data, 0, headerEnd);
                        contentLength = ParseContentLength(head);
                    }
                }
                if (headerEnd >= 0)
                {
                    if (contentLength <= 0) break;
                    if (data.Length >= headerEnd + 4 + contentLength) break;
                }
                if (ms.Length > 2000000) return null;
            }

            if (headerEnd < 0) return null;
            byte[] all = ms.ToArray();
            int bodyLen = Math.Min(contentLength, Math.Max(0, all.Length - headerEnd - 4));
            byte[] bodyBytes = new byte[bodyLen];
            if (bodyLen > 0) Buffer.BlockCopy(all, headerEnd + 4, bodyBytes, 0, bodyLen);

            string[] lines = head.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return null;
            string[] first = lines[0].Split(' ');
            if (first.Length < 2) return null;

            HttpRequestData req = new HttpRequestData();
            req.Method = first[0].ToUpperInvariant();
            req.RawUrl = first[1];
            req.Body = Encoding.UTF8.GetString(bodyBytes);

            string rawPath = req.RawUrl;
            int qIndex = rawPath.IndexOf('?');
            if (qIndex >= 0)
            {
                string query = rawPath.Substring(qIndex + 1);
                rawPath = rawPath.Substring(0, qIndex);
                foreach (string pair in query.Split('&'))
                {
                    if (pair.Length == 0) continue;
                    int eq = pair.IndexOf('=');
                    string k = eq >= 0 ? pair.Substring(0, eq) : pair;
                    string v = eq >= 0 ? pair.Substring(eq + 1) : "";
                    try
                    {
                        k = Uri.UnescapeDataString(k.Replace('+', ' '));
                        v = Uri.UnescapeDataString(v.Replace('+', ' '));
                    }
                    catch { }
                    req.Query[k] = v;
                }
            }
            req.Path = rawPath.Length == 0 ? "/" : rawPath;
            return req;
        }

        private static int ParseContentLength(string head)
        {
            foreach (string line in head.Split(new string[] { "\r\n" }, StringSplitOptions.None))
            {
                int idx = line.IndexOf(':');
                if (idx <= 0) continue;
                string name = line.Substring(0, idx).Trim();
                if (string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase))
                {
                    int val;
                    if (int.TryParse(line.Substring(idx + 1).Trim(), out val))
                        return val;
                }
            }
            return 0;
        }

        private static int IndexOf(byte[] data, byte[] pattern, int start)
        {
            int limit = data.Length - pattern.Length;
            for (int i = start; i <= limit; i++)
            {
                bool ok = true;
                for (int j = 0; j < pattern.Length; j++)
                {
                    if (data[i + j] != pattern[j]) { ok = false; break; }
                }
                if (ok) return i;
            }
            return -1;
        }

        private void WriteResponse(Stream stream, HttpResponse resp)
        {
            string statusText;
            switch (resp.Status)
            {
                case 200: statusText = "OK"; break;
                case 403: statusText = "Forbidden"; break;
                case 404: statusText = "Not Found"; break;
                case 400: statusText = "Bad Request"; break;
                default: statusText = "Internal Server error"; break;
            }
            string header = "HTTP/1.1 " + resp.Status + " " + statusText + "\r\n" +
                "Content-Type: " + resp.ContentType + "\r\n" +
                "Content-Length: " + resp.Body.Length + "\r\n" +
                "Cache-Control: no-store\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(header);
            stream.Write(hb, 0, hb.Length);
            if (resp.Body.Length > 0)
                stream.Write(resp.Body, 0, resp.Body.Length);
            stream.Flush();
        }

        private HttpResponse Dispatch(HttpRequestData req)
        {
            string file = null;
            string contentType = null;
            switch (req.Path)
            {
                case "/":
                case "/index.html":
                    file = "index.html"; contentType = "text/html; charset=utf-8"; break;
                case "/admin":
                case "/admin.html":
                    file = "admin.html"; contentType = "text/html; charset=utf-8"; break;
                case "/app.js":
                    file = "app.js"; contentType = "application/javascript; charset=utf-8"; break;
                case "/app.css":
                    file = "app.css"; contentType = "text/css; charset=utf-8"; break;
                case "/admin.js":
                    file = "admin.js"; contentType = "application/javascript; charset=utf-8"; break;
            }
            if (file != null && req.Method == "GET")
                return FileResponse(file, contentType);

            if (req.Path == "/api/menu" && req.Method == "GET")
                return JsonResponse(_ctx.GetMenuResponse(), 200);

            if (req.Path == "/api/myorder" && req.Method == "GET")
            {
                string name = "";
                req.Query.TryGetValue("name", out name);
                return JsonResponse(_ctx.GetMyOrder(name), 200);
            }

            if (req.Path == "/api/order" && req.Method == "POST")
            {
                OrderRequest r = _ctx.Deserialize<OrderRequest>(req.Body);
                return JsonResponse(_ctx.SubmitOrder(r), 200);
            }

            if (req.Path == "/api/summary" && req.Method == "GET")
            {
                if (!PinOk(req.Query.ContainsKey("pin") ? req.Query["pin"] : ""))
                    return ErrorResponse(403, "Неверный код");
                return JsonResponse(_ctx.GetSummary(), 200);
            }

            if (req.Path == "/api/close" && req.Method == "POST")
            {
                CloseRequest cr = _ctx.Deserialize<CloseRequest>(req.Body);
                if (cr == null || !PinOk(cr.pin))
                    return ErrorResponse(403, "Неверный код");
                _ctx.Store.SetClosed(cr.closed);
                SimpleResponse ok = new SimpleResponse { ok = true };
                return JsonResponse(ok, 200);
            }

            return ErrorResponse(404, "Не найдено");
        }

        private bool PinOk(string pin)
        {
            return !string.IsNullOrEmpty(pin) && string.Equals(pin, _ctx.Config.pin, StringComparison.Ordinal);
        }

        private HttpResponse FileResponse(string fileName, string contentType)
        {
            string full = Path.Combine(_ctx.WwwDir, fileName);
            if (!File.Exists(full))
                return ErrorResponse(404, "Файл не найден: " + fileName);
            HttpResponse r = new HttpResponse();
            r.Status = 200;
            r.ContentType = contentType;
            r.Body = File.ReadAllBytes(full);
            return r;
        }

        private HttpResponse JsonResponse(object obj, int status)
        {
            HttpResponse r = new HttpResponse();
            r.Status = status;
            r.ContentType = "application/json; charset=utf-8";
            r.Body = Encoding.UTF8.GetBytes(_ctx.Serialize(obj));
            return r;
        }

        private HttpResponse ErrorResponse(int status, string message)
        {
            SimpleResponse s = new SimpleResponse { ok = false, error = message };
            return JsonResponse(s, status);
        }
    }
}

