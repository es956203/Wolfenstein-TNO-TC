using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// id Tech .lang string table:   "#key"<tab>"value with \n \t \" escapes"
class LangItem { public string Key, Raw; public int Line; }

static class LangFile {
    static readonly Regex LineRe = new Regex("^\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"\\s*$");

    public static List<LangItem> Read(string path, List<string> errors) {
        var list = new List<LangItem>(); var seen = new HashSet<string>(); int ln = 0;
        foreach (string l0 in File.ReadAllLines(path, Encoding.UTF8)) {
            ln++; string l = l0.TrimEnd('\r'); string t = l.Trim();
            if (t.Length == 0 || t == "{" || t == "}" || t.StartsWith("//")) continue;
            var m = LineRe.Match(l);
            if (!m.Success) { errors.Add("第 " + ln + " 行格式錯誤（應為 \"#鍵名\"<Tab>\"文字\"，文字裡的雙引號要寫成 \\\"）：" + Short(t)); continue; }
            string k = m.Groups[1].Value;
            if (!k.StartsWith("#")) { errors.Add("第 " + ln + " 行：鍵名應該以 # 開頭：" + k); continue; }
            if (!seen.Add(k)) { errors.Add("第 " + ln + " 行：鍵名重複：" + k); continue; }
            list.Add(new LangItem { Key = k, Raw = m.Groups[2].Value, Line = ln });
        }
        return list;
    }

    // Legacy "#key<TAB>value" text exported by older versions of this tool
    public static List<LangItem> ReadTxt(string path, List<string> errors) {
        var list = new List<LangItem>(); var seen = new HashSet<string>(); int ln = 0;
        foreach (string l0 in File.ReadAllLines(path, Encoding.UTF8)) {
            ln++; string l = l0.TrimEnd('\r'); if (l.Trim().Length == 0) continue;
            int t = l.IndexOf('\t');
            if (t < 0) { errors.Add("第 " + ln + " 行：找不到 Tab 分隔符號"); continue; }
            string k = l.Substring(0, t).Trim();
            if (!seen.Add(k)) { errors.Add("第 " + ln + " 行：鍵名重複：" + k); continue; }
            list.Add(new LangItem { Key = k, Raw = Escape(TextTable.Unesc(l.Substring(t + 1))), Line = ln });
        }
        return list;
    }

    public static List<LangItem> Load(string path, List<string> errors) {
        return path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? ReadTxt(path, errors) : Read(path, errors);
    }

    public static void Write(string path, IEnumerable<LangItem> items) {
        var sb = new StringBuilder("// string table\r\n//\r\n\r\n{\r\n");
        foreach (var it in items) sb.Append("\t\"" + it.Key + "\"\t\"" + it.Raw + "\"\r\n");
        sb.Append("}\r\n");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    public static string Unescape(string raw) {
        var sb = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++) {
            if (raw[i] == '\\' && i + 1 < raw.Length) {
                char c = raw[++i];
                if (c == 'n') sb.Append('\n'); else if (c == 't') sb.Append('\t'); else if (c == 'r') { }
                else if (c == '"' || c == '\\') sb.Append(c); else { sb.Append('\\'); sb.Append(c); }
            } else sb.Append(raw[i]);
        }
        return sb.ToString();
    }
    public static string Escape(string s) {
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n").Replace("\t", "\\t");
    }
    // Text as stored in ali213.d12 (same convention as the original ALI213 patch: tab -> space)
    public static string ToGame(string raw) { return Unescape(raw).Replace('\t', ' '); }

    public static string Short(string s) { return s.Length > 60 ? s.Substring(0, 60) + "…" : s; }
}

class Issue { public string Key, Kind, Msg; public int Line; }

static class Checker {
    // codes that must survive translation
    static readonly Regex CodeRe = new Regex(@"\[(?!\d+(?:\.\d+)?\])[^\[\]]{1,12}\]|\^\d|<[A-Z][A-Z0-9_]*>|%%|%[-+0#]*\d*(?:\.\d+)?[dsifuxc]|\{\d+\}|(?<![A-Za-z0-9_])_[a-z][a-z0-9_]+");
    static readonly Regex TimeRe = new Regex(@"\[(\d+(?:\.\d+)?)\]");
    static readonly Regex PrintfRe = new Regex(@"%%|%[-+0#]*\d*(?:\.\d+)?[dsifuxc]");
    static readonly Regex LettersRe = new Regex("[A-Za-z]{3,}");

    public static readonly string[] Kinds = { "代碼不一致", "時間標記", "未翻譯", "語音稿已翻譯", "可能誤轉", "疑似簡體字", "缺少條目", "多餘條目" };

    // Chars Windows' S->T mapping changes, but which are also valid Traditional characters
    const string OkChars = "里干后台面余只准系致才范咸丑卜几松斗谷云丰向朴叶舍借仆冬占困注扎制欲吁凶刮恶迹克症岩杆";
    // Typical OpenCC / phrase-conversion mistakes
    static readonly string[][] Suspicious = {
        new[] { "計程車兵", "「的士兵」被誤轉成「計程車兵」" },
        new[] { "這里", "應為「這裡」" }, new[] { "那里", "應為「那裡」" }, new[] { "哪里", "應為「哪裡」" },
        new[] { "剋", "「克」常被誤轉成「剋」（只有「剋制」「相剋」才用剋）" },
        new[] { "裏", "臺灣慣用「裡」" },
        new[] { "·裡", "外文譯名應用「里」，例如「弗格斯·里德」" },
        new[] { "裡希", "外文譯名應用「里」，例如「海因里希」" },
        new[] { "弗裡", "外文譯名應用「里」，例如「弗里茨」" },
    };

    // Simplified characters that Windows' S->T conversion leaves alone because they are
    // ambiguous (they are also valid Traditional characters in other words).
    static readonly Tuple<Regex, string>[] SimpLeft = {
        Tuple.Create(new Regex("[么于并圣]"), "應為「麼／於／並／聖」"),
        Tuple.Create(new Regex("(?<![皇王太天影])后"), "除了「皇后」等，應為「後」"),
        Tuple.Create(new Regex("[這那哪子間面室堡館店包箱袋夢心山水河湖林道巷庫牢墟窖塔家車城夜]里(?![克茨德塔賽希赫斯奧昂])|里[面頭邊]"), "應為「裡」（外文譯名才用「里」）"),
        Tuple.Create(new Regex("游戲|游蕩"), "應為「遊」"),
        Tuple.Create(new Regex("干[掉嘛得什了這著死]"), "應為「幹」"),
        Tuple.Create(new Regex("[戰格奮]斗|斗犬"), "應為「鬥」"),
        Tuple.Create(new Regex("關系|聯系|家伙|伙計|伙伴|尸|涌|沉淀|防御|特征|剩余|輕松|放松|松開|老板|拜托|[一有]只[^是要有能需會好不]"), "簡轉繁殘留，請改成繁體用字"),
    };

    public static List<Issue> Run(Dictionary<string, LangItem> en, List<LangItem> tc) {
        var res = new List<Issue>();
        var tcKeys = new HashSet<string>(tc.Select(t => t.Key));
        foreach (var t in tc) {
            LangItem e; en.TryGetValue(t.Key, out e);
            if (e == null) { res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "多餘條目", Msg = "英文版沒有這個鍵名（可能是拼錯）" }); continue; }
            var ec = Codes(e.Raw); var tcc = Codes(t.Raw);
            if (!ec.SequenceEqual(tcc)) {
                var missing = Diff(ec, tcc); var extra = Diff(tcc, ec);
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "代碼不一致", Msg = (missing.Count > 0 ? "缺少 " + string.Join(" ", missing) + "  " : "") + (extra.Count > 0 ? "多出 " + string.Join(" ", extra) : "") });
            }
            // printf-style arguments are filled in order, so their ORDER must match English too
            var pe = PrintfRe.Matches(e.Raw).Cast<Match>().Select(x => x.Value).ToList();
            var pt = PrintfRe.Matches(t.Raw).Cast<Match>().Select(x => x.Value).ToList();
            if (ec.SequenceEqual(tcc) && !pe.SequenceEqual(pt))
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "代碼不一致", Msg = "%d、%s 這類代碼的先後順序和英文不同（遊戲會依順序填入數字）：英文 " + string.Join(" ", pe) + "／繁中 " + string.Join(" ", pt) });
            if (Regex.Matches(e.Raw, @"\[\]").Count != Regex.Matches(t.Raw, @"\[\]").Count)
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "時間標記", Msg = "[] 分段標記的數量和英文不同" });
            double last = -1; bool bad = false;
            foreach (Match m in TimeRe.Matches(t.Raw)) { double v; if (double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) { if (v < last) bad = true; last = v; } }
            if (bad && !e.Raw.Equals(t.Raw)) {
                // the English original itself is out of order in a few lines; only flag if ours differs
                var et = TimeRe.Matches(e.Raw).Cast<Match>().Select(x => x.Value).ToList();
                var tt = TimeRe.Matches(t.Raw).Cast<Match>().Select(x => x.Value).ToList();
                if (!et.SequenceEqual(tt)) res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "時間標記", Msg = "字幕時間標記 [秒數] 沒有由小到大排列" });
            }
            if (Regex.IsMatch(t.Raw, @"\[\d+(?:\.\d+)?(?![\d\.]*\s*\])"))
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "時間標記", Msg = "時間標記少了右括號 ]" });
            if (Regex.IsMatch(t.Raw, @"\d{4}-\d\d-\d\dT\d\d:"))
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "可能誤轉", Msg = "日期變成了程式格式（例如 1946-03-01T00:00:00），請改成一般日期" });
            // _spoken entries are spoken-audio transcripts; translating them is not recommended
            if (t.Key.EndsWith("_spoken") && t.Raw != e.Raw)
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "語音稿已翻譯", Msg = "_spoken 語音稿不建議翻譯，建議改回英文原文" });
            if (t.Raw == e.Raw && !t.Key.EndsWith("_spoken") && LettersRe.IsMatch(e.Raw) && !IsUntranslatable(e.Raw))
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "未翻譯", Msg = "和英文完全相同" });
            foreach (var s in Suspicious) if (s[1].Length > 0 && t.Raw.Contains(s[0]))
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "可能誤轉", Msg = "「" + s[0] + "」：" + s[1] });
            foreach (var s in SimpLeft) { var m = s.Item1.Match(t.Raw); if (m.Success)
                res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "疑似簡體字", Msg = "「" + m.Value + "」：" + s.Item2 }); }
            var simp = SimplifiedChars(t.Raw);
            if (simp.Length > 0) res.Add(new Issue { Key = t.Key, Line = t.Line, Kind = "疑似簡體字", Msg = simp });
        }
        foreach (var k in en.Keys) if (!tcKeys.Contains(k))
            res.Add(new Issue { Key = k, Line = 0, Kind = "缺少條目", Msg = "繁中檔沒有這條，打包時會用英文代替" });
        return res;
    }

    static bool IsUntranslatable(string s) {
        string u = Regex.Replace(s, @"\[[^\]]*\]", "").Trim();
        return u.Length < 4 || Regex.IsMatch(u, @"^[A-Z0-9 _\-\(\)\.\+/]+$"); // key names like "PAGE UP", "MOUSE4"
    }

    public static List<string> Codes(string raw) {
        return CodeRe.Matches(raw).Cast<Match>().Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }
    static List<string> Diff(List<string> a, List<string> b) {
        var r = new List<string>(a); foreach (var x in b) r.Remove(x); return r;
    }
    static Dictionary<char, bool> cache = new Dictionary<char, bool>();
    public static string SimplifiedChars(string s) {
        var found = new StringBuilder();
        foreach (char c in s) {
            if (c < 0x4E00 || c > 0x9FFF || OkChars.IndexOf(c) >= 0) continue;
            bool isS;
            if (!cache.TryGetValue(c, out isS)) { isS = ZhConv.ToTraditional(c.ToString()) != c.ToString(); cache[c] = isS; }
            if (isS && found.ToString().IndexOf(c) < 0) found.Append(c);
        }
        if (found.Length == 0) return "";
        var sb = new StringBuilder();
        foreach (char c in found.ToString()) sb.Append(c + "→" + ZhConv.ToTraditional(c.ToString()) + " ");
        return sb.ToString().Trim();
    }

    public static void WriteReport(string path, List<Issue> issues, List<string> parseErrors, string tcPath) {
        var sb = new StringBuilder();
        sb.Append("繁中文本檢查報告  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\r\n檔案：" + tcPath + "\r\n\r\n");
        sb.Append("說明：\r\n");
        sb.Append("  代碼不一致 ─ [eng] [ger] [p1] [vis] ^8 <JOY1> %d %s _attack1 這類代碼要和英文一樣（最常造成遊戲顯示錯誤）\r\n");
        sb.Append("  時間標記   ─ 字幕裡的 [1.85] 是秒數，要由小到大\r\n");
        sb.Append("  未翻譯     ─ 和英文完全相同（鍵名結尾是 _spoken 的語音稿不翻譯，不列入）\r\n");
        sb.Append("  語音稿已翻譯 ─ 鍵名結尾是 _spoken 的語音稿不建議翻譯，請保持英文原文\r\n");
        sb.Append("  可能誤轉   ─ 簡轉繁軟體常見的錯字，請人工確認\r\n");
        sb.Append("  疑似簡體字 ─ 只是提示，有些字繁簡通用（例如「里程」的里），請自行判斷\r\n\r\n");
        if (parseErrors.Count > 0) {
            sb.Append("■ 格式錯誤（必須修正，否則無法打包）：" + parseErrors.Count + " 處\r\n");
            foreach (var e in parseErrors) sb.Append("  " + e + "\r\n");
            sb.Append("\r\n");
        }
        sb.Append("■ 統計\r\n");
        foreach (var k in Kinds) sb.Append("  " + k + "：" + issues.Count(i => i.Kind == k) + "\r\n");
        sb.Append("\r\n");
        foreach (var k in Kinds) {
            var list = issues.Where(i => i.Kind == k).ToList(); if (list.Count == 0) continue;
            sb.Append("■ " + k + "（" + list.Count + "）\r\n");
            foreach (var i in list) sb.Append("  " + (i.Line > 0 ? "第 " + i.Line + " 行  " : "") + i.Key + "  " + i.Msg + "\r\n");
            sb.Append("\r\n");
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }
}
