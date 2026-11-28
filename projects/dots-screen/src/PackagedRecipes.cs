using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DotsScreen {
    internal static class PackagedRecipes {
        static readonly Lazy<Dictionary<string,Dictionary<string,object>>> catalog =
            new Lazy<Dictionary<string,Dictionary<string,object>>>(() => {
                try { return Load(); }
                catch (Exception error) {
                    LoadError = error.GetBaseException().Message;
                    return new Dictionary<string,Dictionary<string,object>>(StringComparer.OrdinalIgnoreCase);
                }
            });
        static readonly string[] programTypes = {"native_system","desktop_app","browser_app"};
        static readonly HashSet<string> PaintProgramNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Microsoft Paint", "MS Paint", "Paint", "mspaint", "mspaint.exe"
        };
        internal static string LoadError { get; private set; }

        static Dictionary<string,Dictionary<string,object>> Load() {
            var rows = new Dictionary<string,Dictionary<string,object>>(StringComparer.OrdinalIgnoreCase);
            using (var stream = typeof(PackagedRecipes).Assembly.GetManifestResourceStream("DotsScreen.Recipes.json")) {
                if (stream == null) throw new InvalidDataException("This build has no bundled recipes.");
                using (var reader = new StreamReader(stream)) {
                    foreach (object raw in FlowJson.Array(CaptureApi.Json().DeserializeObject(reader.ReadToEnd()))) {
                        var row = FlowJson.Obj(raw);
                        FlowJson.Keys(row,"revision","definition","note");
                        var definition = FlowJson.Obj(row["definition"]);
                        FlowCompiler.CheckDefinition(definition);
                        var name = FlowJson.Str(definition,"name");
                        if (!name.StartsWith("recipes.",StringComparison.Ordinal) || !definition.ContainsKey("category"))
                            throw new InvalidDataException("Packaged recipes need a recipes.* name and category.");
                        FlowJson.Int(row,"revision",0,1,Int32.MaxValue);
                        row["savedUtc"] = null;
                        row["origin"] = "packaged";
                        rows.Add(name,row);
                    }
                }
            }
            return rows;
        }

        internal static IEnumerable<string> Names { get { return catalog.Value.Keys; } }

        internal static Dictionary<string,object> Get(string name) {
            Dictionary<string,object> row;
            return catalog.Value.TryGetValue(name,out row) ? FlowJson.Obj(FlowJson.Copy(row)) : null;
        }

        internal static void CheckCategory(Dictionary<string,object> category) {
            FlowJson.Keys(category,"program_type","program","activity");
            if (!programTypes.Contains(FlowJson.Str(category,"program_type")))
                throw new ArgumentException("program_type must be native_system, desktop_app, or browser_app.");
            foreach (var key in new[]{"program","activity"}) {
                var value = FlowJson.Str(category,key);
                if (String.IsNullOrWhiteSpace(value) || value.Length > 80)
                    throw new ArgumentException("Recipe category "+key+" needs 1–80 characters.");
            }
        }

        internal static bool Matches(Dictionary<string,object> category,string programType,string program) {
            if (category == null) return program == "" && (programType == "" || programType == "uncategorized");
            string type = FlowJson.Str(category,"program_type");
            string name = FlowJson.Str(category,"program");
            return (programType == "" || type == programType) && MatchesProgram(type,name,program);
        }
        static bool MatchesProgram(string type,string name,string query) {
            query=query.Trim();
            if(query==""||String.Equals(name,query,StringComparison.OrdinalIgnoreCase))return true;
            if(type=="desktop_app"&&PaintProgramNames.Contains(query))return PaintProgramNames.Contains(name);
            var words=System.Text.RegularExpressions.Regex.Split(name.ToLowerInvariant(),@"[^\p{L}\p{N}]+");
            var parts=System.Text.RegularExpressions.Regex.Split(query.ToLowerInvariant(),@"[^\p{L}\p{N}]+").Where(s=>s.Length>0).ToArray();
            return parts.Length>0&&parts.All(p=>p.Length>=2&&words.Any(w=>w.StartsWith(p,StringComparison.Ordinal)));
        }

        internal static void CheckFilter(string programType) {
            if (programType != "" && programType != "uncategorized" && !programTypes.Contains(programType))
                throw new ArgumentException("Unknown program_type. Use native_system, desktop_app, browser_app, or uncategorized.");
        }
    }
}
