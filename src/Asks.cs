// Sesi yang tunggu reply atau feedback, dibaca (read-only) dari data app Claude:
//   %APPDATA%\Claude\claude-code-sessions\...\local_*.json  (tajuk, ringkasan turn terakhir)
//   %APPDATA%\Claude\claude_desktop_config.json             (section sidebar)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace ClaudeIsland
{
    public class AskView
    {
        public string HostId, Title, Section, Need;
        public bool Review;             // kerja siap tunggu kau semak (bukan soalan)
        public DateTime At;
    }

    class AskReader
    {
        class Cached { public DateTime Stamp; public AskView Ask; }

        readonly string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude");
        readonly Dictionary<string, Cached> files = new Dictionary<string, Cached>();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
        Dictionary<string, string> sections = new Dictionary<string, string>();   // hostId -> nama section
        DateTime sectionsStamp;
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // busy = sesi yang tengah jalan sekarang; ringkasan lama dia tak dikira.
        public List<AskView> Collect(HashSet<string> busy)
        {
            var list = new List<AskView>();
            var root = Path.Combine(app, "claude-code-sessions");
            if (!Directory.Exists(root)) return list;
            ReadSections();
            foreach (var file in Directory.GetFiles(root, "local_*.json", SearchOption.AllDirectories))
            {
                try
                {
                    var stamp = File.GetLastWriteTimeUtc(file);
                    Cached c;
                    if (!files.TryGetValue(file, out c) || c.Stamp != stamp)
                        files[file] = c = new Cached { Stamp = stamp, Ask = Read(file) };
                    if (c.Ask == null || busy.Contains(c.Ask.HostId)) continue;
                    string section;
                    c.Ask.Section = sections.TryGetValue(c.Ask.HostId, out section) ? section : "";
                    list.Add(c.Ask);
                }
                catch (IOException) { }             // fail tengah ditulis, cuba lagi tick depan
                catch (ArgumentException) { }
                catch (UnauthorizedAccessException) { }
            }
            return list.OrderByDescending(a => a.At).ToList();
        }

        AskView Read(string file)
        {
            var d = Parse(file);
            if (d == null || True(d, "isArchived")) return null;
            var summary = Obj(d, "postTurnSummary");
            if (summary == null) return null;
            var category = Str(summary, "status_category");
            if (category != "blocked" && category != "review_ready") return null;
            // Ringkasan mesti untuk turn yang paling akhir.
            if (Str(d, "postTurnSummaryFor") != Str(d, "lastAssistantUuid")) return null;

            var need = Str(summary, "needs_action");
            if (need.Length == 0) need = Str(summary, "status_detail");
            object at;
            if (!d.TryGetValue("lastTurnEdgeAt", out at) || at == null) d.TryGetValue("lastActivityAt", out at);
            return new AskView
            {
                HostId = Str(d, "sessionId"),
                Title = Str(d, "title"),
                Need = need,
                Review = category == "review_ready",
                At = at == null ? File.GetLastWriteTimeUtc(file) : Epoch.AddMilliseconds(Convert.ToDouble(at))
            };
        }

        void ReadSections()
        {
            var file = Path.Combine(app, "claude_desktop_config.json");
            try
            {
                if (!File.Exists(file)) return;
                var stamp = File.GetLastWriteTimeUtc(file);
                if (stamp == sectionsStamp) return;
                var map = new Dictionary<string, string>();
                var scopes = Obj(Obj(Obj(Parse(file), "preferences"), "epitaxyPrefs"), "dframe-group-scopes");
                if (scopes != null)
                    // Satu kunci "akaun/organisasi" bagi setiap set section.
                    foreach (var org in scopes.Values.OfType<Dictionary<string, object>>())
                        {
                            object raw;
                            var groups = org.TryGetValue("groups", out raw) ? raw as object[] : null;
                            var assigned = Obj(org, "assignments");
                            if (groups == null || assigned == null) continue;
                            var names = groups.OfType<Dictionary<string, object>>().ToDictionary(g => Str(g, "id"), g => Str(g, "name"));
                            foreach (var pair in assigned)
                            {
                                string name;
                                if (pair.Key.StartsWith("code:") && names.TryGetValue(Convert.ToString(pair.Value), out name))
                                    map[pair.Key.Substring(5)] = name;
                            }
                        }
                sections = map;
                sectionsStamp = stamp;
            }
            catch (IOException) { }
            catch (ArgumentException) { }
        }

        Dictionary<string, object> Parse(string file)
        {
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8))
                return json.DeserializeObject(r.ReadToEnd()) as Dictionary<string, object>;
        }

        static Dictionary<string, object> Obj(Dictionary<string, object> d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null;
        }
        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v as string ?? "" : ""; }
        static bool True(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }
    }
}
