using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Collections.Generic;

static class Program {
    [STAThread]
    static int Main(string[] a) {
        if (a.Length == 0) { Gui.Run(); return 0; }
        // command line (used for testing / advanced users)
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        try {
            switch (a[0]) {
                case "unpack": File.WriteAllBytes(a[2], Container.Unpack(File.ReadAllBytes(a[1]))); return 0;
                case "pack": File.WriteAllBytes(a[2], Container.Pack(File.ReadAllBytes(a[1]))); return 0;
                case "unpackdbg": Lzx.Debug = true; Container.Unpack(File.ReadAllBytes(a[1])); return 0;
                case "check": { var m = Core.EnsureData(); if (m.Count > 0) { Log.W("缺少：" + string.Join("、", m)); return 1; } Log.W(Core.Summary(Core.Load())); return 0; }
                case "build": { Core.EnsureData(); var p = Core.Load(); Log.W(Core.Summary(p)); return Core.Build(p) ? 0 : 1; }
                case "install": Core.Install(); return 0;
                case "uninstall": Core.Uninstall(); return 0;
                case "release": Core.MakeRelease(); return 0;
                case "serve": { Core.EnsureData(); Log.W(EditorServer.Start()); Thread.Sleep(Timeout.Infinite); return 0; }
                case "editorhtml": { Core.EnsureData(); var p = Core.Load(); File.WriteAllText(a[1], Editor.Build(p), new UTF8Encoding(false)); return 0; }
            }
            Log.W("用法: 繁中補丁工具 [check|build|install|uninstall|release|unpack|pack]（不加參數會開啟視窗）");
            return 1;
        } catch (Exception e) { Log.W("錯誤: " + e.Message); return 2; }
    }
}

// Builds the editor page with the current English / Traditional Chinese text embedded.
static class Editor {
    static string J(string s) {
        if (s == null) return "null";
        var sb = new StringBuilder("\"");
        foreach (char c in s) {
            switch (c) {
                case '"': sb.Append("\\\""); break; case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break; case '\r': sb.Append("\\r"); break; case '\t': sb.Append("\\t"); break;
                case '<': sb.Append("\\u003c"); break; case '>': sb.Append("\\u003e"); break; case '&': sb.Append("\\u0026"); break;
                case (char)0x2028: sb.Append("\\u2028"); break; case (char)0x2029: sb.Append("\\u2029"); break;
                default: if (c < 0x20) sb.Append("\\u" + ((int)c).ToString("x4")); else sb.Append(c); break;
            }
        }
        return sb.Append('"').ToString();
    }
    public static string Build(Project p) {
        var tcMap = new Dictionary<string, LangItem>(); foreach (var t in p.Tc) tcMap[t.Key] = t;
        var hints = new Dictionary<string, List<string>>();
        foreach (var i in p.Issues) if (i.Kind == "疑似簡體字" || i.Kind == "可能誤轉") {
            if (!hints.ContainsKey(i.Key)) hints[i.Key] = new List<string>();
            hints[i.Key].Add(i.Kind + "：" + i.Msg);
        }
        var keys = p.En.Select(e => e.Key).ToList(); var seen = new HashSet<string>(keys);
        foreach (var t in p.Tc) if (seen.Add(t.Key)) keys.Add(t.Key);
        var sb = new StringBuilder("[");
        bool first = true;
        foreach (var k in keys) {
            LangItem e, t; List<string> h;
            p.EnMap.TryGetValue(k, out e); tcMap.TryGetValue(k, out t); hints.TryGetValue(k, out h);
            if (!first) sb.Append(",\n"); first = false;
            sb.Append("[" + J(k) + "," + J(e == null ? "" : LangFile.Unescape(e.Raw)) + "," + J(t == null ? null : LangFile.Unescape(t.Raw)) + "," + J(h == null ? "" : string.Join("；", h)) + "]");
        }
        sb.Append("]");
        string tpl;
        using (var st = typeof(Editor).Assembly.GetManifestResourceStream("editor.html"))
        using (var r = new StreamReader(st, Encoding.UTF8)) tpl = r.ReadToEnd();
        return tpl.Replace("/*__DATA__*/[]", sb.ToString()).Replace("__STAMP__", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
    }
}

// Tiny local web server: serves the editor and receives its automatic saves.
// Only listens on localhost while the tool window is open.
static class EditorServer {
    static HttpListener listener;
    public static string Url;
    public static Action Saved;   // notified after each successful save
    public static string Start() {
        if (Url != null) return Url;
        for (int port = 47213; port < 47233; port++) {
            try {
                var l = new HttpListener(); l.Prefixes.Add("http://localhost:" + port + "/"); l.Start();
                listener = l; Url = "http://localhost:" + port + "/";
                var th = new Thread(Loop) { IsBackground = true }; th.Start();
                return Url;
            } catch { }
        }
        throw new Exception("無法啟動編輯器（連接埠被占用）。");
    }
    static void Loop() {
        while (listener != null && listener.IsListening) {
            HttpListenerContext c;
            try { c = listener.GetContext(); } catch { return; }
            try { Handle(c); } catch (Exception e) { try { Reply(c, 500, "text/plain", e.Message); } catch { } }
        }
    }
    static void Handle(HttpListenerContext c) {
        string path = c.Request.Url.AbsolutePath;
        if (c.Request.HttpMethod == "GET" && (path == "/" || path == "/index.html")) {
            var p = Core.Load();
            Reply(c, 200, "text/html; charset=utf-8", Editor.Build(p));
        } else if (c.Request.HttpMethod == "GET" && path == "/ping") {
            Reply(c, 200, "application/json", "{\"ok\":true}");
        } else if (c.Request.HttpMethod == "POST" && path == "/save") {
            // only accept saves coming from our own page
            string origin = c.Request.Headers["Origin"];
            if (origin != null && Url != null && !Url.StartsWith(origin)) { Reply(c, 403, "text/plain", "forbidden"); return; }
            string body; using (var r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
            string err = Core.SaveLang(body);
            Reply(c, 200, "application/json", err == null ? "{\"ok\":true}" : "{\"ok\":false,\"msg\":" + JsonStr(err) + "}");
            if (err == null && Saved != null) Saved();
        } else Reply(c, 404, "text/plain", "not found");
    }
    static string JsonStr(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n") + "\""; }
    static void Reply(HttpListenerContext c, int code, string type, string text) {
        byte[] b = Encoding.UTF8.GetBytes(text);
        c.Response.StatusCode = code; c.Response.ContentType = type;
        c.Response.Headers["Cache-Control"] = "no-store";
        c.Response.ContentLength64 = b.Length; c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close();
    }
    public static void Stop() { try { if (listener != null) listener.Stop(); } catch { } listener = null; Url = null; }
}
