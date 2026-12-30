// Baca keadaan sesi Claude Code dari fail tempatan (read-only).
// Sumber: ~/.claude/sessions/*.json (status) dan ~/.claude/projects/*/<sessionId>.jsonl (tool, plan).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ClaudeIsland
{
    public enum State { Render, Waiting, Running, Done, Idle }

    public class Step { public string Text; public string Status; }

    public class SessionView
    {
        public string Id, HostId, Name, Project, Action, CurrentStep;
        public State State;
        public DateTime Since;          // mula turn (busy) atau masa siap (idle)
        public DateTime StatusAt;
        public int StepsDone, StepsTotal, Agents;
    }

    public class RenderProc { public string Name; public int Count; public DateTime Since; }

    public class Snapshot
    {
        public List<SessionView> Sessions = new List<SessionView>();
        public List<RenderProc> Renders = new List<RenderProc>();
        public List<AskView> Asks = new List<AskView>();          // tunggu reply atau feedback
        public HashSet<string> Cleared = new HashSet<string>();    // siap dan dah /compact: tak ditunjuk
    }

    class ToolCall { public string Name, Detail; public DateTime At; public bool Render; }

    class Transcript
    {
        public string Path;
        public long Offset;
        public Dictionary<string, ToolCall> Pending = new Dictionary<string, ToolCall>();
        public List<string> PendingOrder = new List<string>();
        public List<Step> Plan = new List<Step>();
        public string LastAction = "";
        public bool Compacted;          // /compact manual, belum ada kerja baru selepasnya

        public void ClearPending() { Pending.Clear(); PendingOrder.Clear(); }
    }

    public class Collector
    {
        readonly string root = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        readonly Dictionary<string, Transcript> transcripts = new Dictionary<string, Transcript>();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static readonly Regex RenderWords = BuildRenderWords();
        readonly AskReader asks = new AskReader();

        // render-words.txt sebelah exe (satu nama skrip sebaris) tambah arahan sendiri yang dikira render.
        static Regex BuildRenderWords()
        {
            var words = new List<string> { "ffmpeg", "aerender", "whisperx", @"render(\.js|\.py)?", "hyperframes render", "remotion render", "blender" };
            var extra = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "render-words.txt");
            if (File.Exists(extra))
                words.AddRange(File.ReadAllLines(extra).Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => Regex.Escape(l)));
            return new Regex(@"\b(" + string.Join("|", words.ToArray()) + @")\b", RegexOptions.IgnoreCase);
        }
        static readonly string[] RenderExe = { "ffmpeg", "aerender", "blender", "Adobe Media Encoder" };

        public Snapshot Collect()
        {
            var snap = new Snapshot();
            var dir = System.IO.Path.Combine(root, "sessions");
            if (Directory.Exists(dir))
            {
                foreach (var file in Directory.GetFiles(dir, "*.json"))
                {
                    try
                    {
                        var view = ReadSession(file, snap.Cleared);
                        if (view != null) snap.Sessions.Add(view);
                    }
                    catch (IOException) { }             // fail tengah ditulis, cuba lagi tick depan
                    catch (ArgumentException) { }       // JSON separuh siap
                }
            }
            snap.Sessions = snap.Sessions.OrderBy(s => (int)s.State).ThenByDescending(s => s.Since).ToList();
            snap.Renders = FindRenders();
            snap.Asks = asks.Collect(new HashSet<string>(snap.Sessions
                .Where(s => s.State == State.Running || s.State == State.Render || s.State == State.Waiting)
                .Select(s => s.HostId)));
            return snap;
        }

        SessionView ReadSession(string file, HashSet<string> cleared)
        {
            var s = json.DeserializeObject(ReadShared(file)) as Dictionary<string, object>;
            if (s == null || !Alive(Num(s, "pid"))) return null;
            var id = Str(s, "sessionId");
            if (id.Length == 0) return null;

            var t = GetTranscript(id);
            if (t != null) Advance(t);

            // Yui dah /compact sesi yang siap: keluarkan dari Island. Prompt baru akan munculkan balik.
            // Compact automatik tak dikira sebab kerja mungkin belum siap.
            if (t != null && t.Compacted && Str(s, "status") == "idle") { cleared.Add(id); return null; }

            var cwd = Str(s, "cwd").TrimEnd('\\', '/');
            var v = new SessionView
            {
                Id = id,
                HostId = Str(s, "hostSessionId"),
                Name = Str(s, "name"),
                Project = System.IO.Path.GetFileName(cwd),
                Action = "",
                CurrentStep = ""
            };
            if (v.Name.Length == 0) v.Name = v.Project;

            var status = Str(s, "status");
            var statusAt = FromMs(Num(s, "statusUpdatedAt"));
            var prompted = FromMs(Num(s, "promptedAt"));
            v.StatusAt = statusAt;

            if (t != null)
            {
                v.StepsTotal = t.Plan.Count;
                v.StepsDone = t.Plan.Count(p => p.Status == "completed");
                var cur = t.Plan.FirstOrDefault(p => p.Status == "in_progress");
                if (cur != null) v.CurrentStep = cur.Text;
            }

            if (status == "idle")
            {
                v.Since = statusAt;
                v.State = (DateTime.UtcNow - statusAt).TotalMinutes < 10 ? State.Done : State.Idle;
                v.Action = v.State == State.Done ? "Siap, tengok hasil" : "Senyap";
                return v;
            }

            v.Since = prompted > Epoch ? prompted : statusAt;
            v.State = State.Running;
            v.Action = "Tengah fikir";

            var calls = t == null ? new List<ToolCall>() : t.PendingOrder.Select(k => t.Pending[k]).ToList();
            v.Agents = calls.Count(c => c.Name == "Agent" || c.Name == "Task");
            if (calls.Count > 0) v.Action = calls[calls.Count - 1].Detail;
            else if (t != null && t.LastAction.Length > 0) v.Action = "Fikir, lepas " + t.LastAction;

            var render = calls.LastOrDefault(c => c.Render);
            if (render != null) { v.State = State.Render; v.Action = render.Detail; }

            var ask = calls.LastOrDefault(c => c.Name == "AskUserQuestion" || c.Name == "ExitPlanMode");
            if (ask != null || status.StartsWith("waiting"))
            {
                v.State = State.Waiting;
                v.Action = ask != null && ask.Name == "AskUserQuestion" ? "Tunggu jawapan kau" : "Tunggu kebenaran kau";
            }
            return v;
        }

        Transcript GetTranscript(string id)
        {
            Transcript t;
            if (transcripts.TryGetValue(id, out t)) return t;
            var projects = System.IO.Path.Combine(root, "projects");
            if (!Directory.Exists(projects)) return null;
            foreach (var d in Directory.GetDirectories(projects))
            {
                var p = System.IO.Path.Combine(d, id + ".jsonl");
                if (File.Exists(p)) return transcripts[id] = new Transcript { Path = p };
            }
            return null;
        }

        // Baca baris baru sahaja sejak tick lepas.
        void Advance(Transcript t)
        {
            using (var fs = new FileStream(t.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length < t.Offset) { t.Offset = 0; t.ClearPending(); t.Plan.Clear(); t.Compacted = false; }
                if (fs.Length == t.Offset) return;
                fs.Seek(t.Offset, SeekOrigin.Begin);
                var line = new MemoryStream();
                var buf = new byte[65536];
                long consumed = t.Offset;
                int n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                {
                    int start = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (buf[i] != (byte)'\n') continue;
                        line.Write(buf, start, i - start);
                        consumed += line.Length + 1;
                        Parse(t, Encoding.UTF8.GetString(line.ToArray()));
                        line.SetLength(0);
                        start = i + 1;
                    }
                    line.Write(buf, start, n - start);
                }
                t.Offset = consumed;
            }
        }

        void Parse(Transcript t, string text)
        {
            if (text.Length > 1000000)
            {
                // Baris besar (gambar dll): cukup tutup tool yang berkenaan.
                foreach (Match m in Regex.Matches(text, "\"tool_use_id\":\"([^\"]+)\""))
                    Finish(t, m.Groups[1].Value);
                return;
            }
            Dictionary<string, object> o;
            try { o = json.DeserializeObject(text) as Dictionary<string, object>; }
            catch (ArgumentException) { return; }
            if (o == null || Flag(o, "isSidechain") || Flag(o, "isMeta")) return;

            var type = Str(o, "type");
            if (type == "system" && Str(o, "subtype") == "compact_boundary")
            {
                var meta = Get(o, "compactMetadata") as Dictionary<string, object>;
                t.Compacted = meta != null && Str(meta, "trigger") == "manual";
                return;
            }
            if (type != "assistant" && type != "user") return;
            var msg = Get(o, "message") as Dictionary<string, object>;
            if (msg == null) return;

            var content = Get(msg, "content");
            if (t.Compacted && IsNewWork(o, type, msg, content)) t.Compacted = false;
            if (content is string)
            {
                if (type == "user") t.ClearPending();     // prompt baru: turn lama dah tamat
                return;
            }
            var blocks = content as object[];
            if (blocks == null) return;

            DateTime at;
            if (!DateTime.TryParse(Str(o, "timestamp"), null, System.Globalization.DateTimeStyles.AdjustToUniversal, out at))
                at = DateTime.UtcNow;

            foreach (var raw in blocks)
            {
                var b = raw as Dictionary<string, object>;
                if (b == null) continue;
                var bt = Str(b, "type");
                if (bt == "tool_result") Finish(t, Str(b, "tool_use_id"));
                if (bt != "tool_use") continue;

                var name = Str(b, "name");
                var input = Get(b, "input") as Dictionary<string, object> ?? new Dictionary<string, object>();
                if (name.EndsWith("update_plan") || name == "TodoWrite") { ApplyPlan(t, input); continue; }
                if (name.EndsWith("wrap_up")) { foreach (var p in t.Plan) p.Status = "completed"; continue; }
                if (name == "MarkChapter") continue;

                var id = Str(b, "id");
                var command = Str(input, "command");
                t.Pending[id] = new ToolCall
                {
                    Name = name,
                    Detail = Describe(name, input),
                    At = at,
                    Render = ((name == "Bash" || name == "PowerShell") && RenderWords.IsMatch(command))
                             || name.Contains("render_video") || name.Contains("video_render")
                };
                t.PendingOrder.Add(id);
            }
        }

        // Prompt atau balasan sebenar, bukan ringkasan compact atau baris arahan tempatan (/compact, /model).
        static bool IsNewWork(Dictionary<string, object> o, string type, Dictionary<string, object> msg, object content)
        {
            if (Flag(o, "isCompactSummary")) return false;
            if (type == "assistant") return Str(msg, "model") != "<synthetic>";
            var text = content as string;
            return text == null || !(text.StartsWith("<command-") || text.StartsWith("<local-command-"));
        }

        static void Finish(Transcript t, string id)
        {
            ToolCall c;
            if (!t.Pending.TryGetValue(id, out c)) return;
            t.LastAction = c.Detail;
            t.Pending.Remove(id);
            t.PendingOrder.Remove(id);
        }

        static void ApplyPlan(Transcript t, Dictionary<string, object> input)
        {
            var items = (Get(input, "items") ?? Get(input, "todos")) as object[];
            if (items != null)
            {
                t.Plan = items.OfType<Dictionary<string, object>>()
                    .Select(i => new Step { Text = Str(i, "content"), Status = Str(i, "status") }).ToList();
                return;
            }
            if (Flag(input, "advance"))
            {
                var cur = t.Plan.FirstOrDefault(p => p.Status == "in_progress");
                if (cur != null) cur.Status = "completed";
                var next = t.Plan.FirstOrDefault(p => p.Status == "pending");
                if (next != null) next.Status = "in_progress";
            }
            var done = Get(input, "done") as object[];
            if (done != null)
                foreach (var d in done)
                {
                    int i = Convert.ToInt32(d) - 1;
                    if (i >= 0 && i < t.Plan.Count) t.Plan[i].Status = "completed";
                }
            if (Get(input, "start") != null)
            {
                int i = Convert.ToInt32(Get(input, "start")) - 1;
                if (i >= 0 && i < t.Plan.Count) t.Plan[i].Status = "in_progress";
            }
        }

        static string Describe(string name, Dictionary<string, object> input)
        {
            var desc = Str(input, "description");
            var file = System.IO.Path.GetFileName(Str(input, "file_path").Replace('/', '\\'));
            switch (name)
            {
                case "Bash":
                case "PowerShell": return desc.Length > 0 ? desc : "Jalankan arahan";
                case "Read": return "Baca " + file;
                case "Write": return "Tulis " + file;
                case "Edit": return "Edit " + file;
                case "Grep":
                case "Glob": return "Cari dalam fail";
                case "Agent":
                case "Task": return "Subagent: " + desc;
                case "Skill": return "Skill " + Str(input, "skill");
                case "WebSearch": return "Cari di web";
                case "WebFetch": return "Baca laman web";
                case "ToolSearch": return "Muat tool";
            }
            if (name.StartsWith("mcp__"))
            {
                var parts = name.Split(new[] { "__" }, StringSplitOptions.RemoveEmptyEntries);
                var server = parts.Length > 2 ? parts[1] : "";
                if (server.Length > 30 || Regex.IsMatch(server, "^[0-9a-f]{8}-")) server = "connector";
                return server + ": " + parts[parts.Length - 1].Replace('_', ' ');
            }
            return name;
        }

        List<RenderProc> FindRenders()
        {
            var list = new List<RenderProc>();
            foreach (var exe in RenderExe)
            {
                var procs = Process.GetProcessesByName(exe);
                if (procs.Length == 0) continue;
                var since = DateTime.UtcNow;
                foreach (var p in procs)
                {
                    try { var st = p.StartTime.ToUniversalTime(); if (st < since) since = st; }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                    p.Dispose();
                }
                list.Add(new RenderProc { Name = exe, Count = procs.Length, Since = since });
            }
            return list;
        }

        static bool Alive(long pid)
        {
            if (pid <= 0) return false;
            try
            {
                using (var p = Process.GetProcessById((int)pid))
                    return p.ProcessName.IndexOf("claude", StringComparison.OrdinalIgnoreCase) >= 0
                        || p.ProcessName.Equals("node", StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        static string ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8))
                return r.ReadToEnd();
        }

        static DateTime FromMs(long ms) { return Epoch.AddMilliseconds(ms); }
        static object Get(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v : null; }
        static string Str(Dictionary<string, object> d, string k) { return Get(d, k) as string ?? ""; }
        static bool Flag(Dictionary<string, object> d, string k) { var v = Get(d, k); return v is bool && (bool)v; }
        static long Num(Dictionary<string, object> d, string k)
        {
            var v = Get(d, k);
            return v == null || v is string ? 0 : Convert.ToInt64(v);
        }
    }
}
