using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DotsScreen {
    internal static class RecipeSearch {
        static readonly HashSet<string> QueryNoise = new HashSet<string> {
            "a", "an", "the", "to", "in", "on", "for", "with", "of", "from", "using", "how", "i", "my", "can", "me"
        };

        internal static string[] Tags(Dictionary<string,object> definition) {
            object value;
            if (!definition.TryGetValue("search_tags",out value)) return new string[0];
            var tags = FlowJson.Array(value);
            if (tags.Count > 10 || tags.Cast<object>().Any(tag => !(tag is string) ||
                String.IsNullOrWhiteSpace((string)tag) || ((string)tag).Length > 60 || ((string)tag).Any(Char.IsControl)))
                throw new ArgumentException("search_tags accepts up to 10 short strings of 1–60 characters each.");
            return tags.Cast<string>().ToArray();
        }

        static string[] Words(string value) {
            return Regex.Matches(value.ToLowerInvariant(), @"[\p{L}\p{N}]+").Cast<Match>()
                .Select(match => match.Value).Where(word => !QueryNoise.Contains(word)).ToArray();
        }

        static int Rank(string[] query, string name, string text, string[] tags, out int matched) {
            matched = query.Length;
            if (query.Length == 0) return 0;
            string phrase = String.Join(" ",query);
            if (String.Join(" ",Words(name)) == phrase) return 3;
            if (tags.Any(tag => String.Join(" ",Words(tag)) == phrase)) return 2;
            var words = Words(String.Join(" ",new[]{name,text}.Concat(tags)));
            matched = query.Count(word => words.Any(candidate => candidate.StartsWith(word,StringComparison.Ordinal)));
            return matched == query.Length ? 1 : -1;
        }

        sealed class MatchRow {
            internal string Name, Origin, Description, CoordinateSpace;
            internal int Rank, Matched;
            internal object Revision;
            internal Dictionary<string,object> Definition, Category;
            internal string[] Tags;

            internal object Result() {
                object parameters, contract;
                Definition.TryGetValue("parameters",out parameters);
                Definition.TryGetValue("contract",out contract);
                return new { name=Name, revision=Revision, origin=Origin, description=Description, category=Category,
                    search_tags=Tags, contract, parameters=parameters ?? new Dictionary<string,object>(),
                    coordinate_space=CoordinateSpace, match=Rank<0?"partial":Rank>0?"full":"browse",
                    inspect=new { tool="body_functions", arguments=new { action="get", name=Name, revision=Revision } },
                    invoke=new { tool="body_flow", arguments=new { action="start", name=Name, revision=Revision, observe=true } } };
            }
        }

        internal static object Search(FunctionLibrary library, string query, string origin, string programType, string program, int offset, int limit) {
            if (!new[]{"all","packaged","saved"}.Contains(origin)) throw new ArgumentException("Unknown recipe origin.");
            PackagedRecipes.CheckFilter(programType);
            var words = Words(query);
            var matches = new List<MatchRow>();
            var unreadable = new List<string>();
            lock (library.SyncRoot) {
                foreach (var name in library.RecipeNames(origin)) {
                    try {
                        var row = origin=="packaged"?library.GetPackagedRevision(name):library.GetDefinitionRevision(name);
                        if(row==null)continue;
                        var source = FlowJson.Str(row,"origin","saved");
                        if (origin!="all" && origin!=source) continue;
                        var definition = FlowJson.Obj(row["definition"]);
                        var category = definition.ContainsKey("category")?FlowJson.Obj(definition["category"]):null;
                        if (!PackagedRecipes.Matches(category,programType,program)) continue;
                        string description = FlowJson.Str(definition,"description", "");
                        string text = category==null ? description : description + " " + FlowJson.Str(category,"program") + " " + FlowJson.Str(category,"activity");
                        var tags = Tags(definition);
                        int matched;
                        int rank = Rank(words,name,text,tags,out matched);
                        if (rank >= 0 || !String.IsNullOrWhiteSpace(program) && matched>0) matches.Add(new MatchRow { Name=name, Revision=row["revision"], Origin=source,
                            Description=description, Definition=definition, Category=category, Tags=tags, Rank=rank, Matched=matched,
                            CoordinateSpace=FlowJson.Str(definition,"coordinate_space","desktop_pixels") });
                    } catch (Exception error) {
                        if (!(error is IOException || error is ArgumentException || error is InvalidOperationException ||
                            error is KeyNotFoundException || error is UnauthorizedAccessException)) throw;
                        unreadable.Add(name);
                    }
                }
            }
            bool partial = matches.Count>0 && matches.All(item=>item.Rank<0);
            if (!partial) matches.RemoveAll(item=>item.Rank<0);
            var page = matches.OrderByDescending(item=>item.Rank).ThenByDescending(item=>item.Matched).ThenBy(item=>item.Origin!="packaged")
                .ThenBy(item=>item.Name,StringComparer.Ordinal).Skip(offset).Take(limit).Select(item=>item.Result()).ToArray();
            return new { ok=true, recipes=page, total=matches.Count, match=words.Length==0?"browse":partial?"partial":matches.Count>0?"full":"none", unreadable=unreadable.Take(10).ToArray(), unreadable_count=unreadable.Count,
                packaged_recipe_error = origin!="saved" && library.ShowPackaged ? PackagedRecipes.LoadError : null,
                next=page.Length>0 && offset+page.Length<matches.Count ? (object)new { tool="body_recipes",
                    arguments=new { query, origin, program_type=programType, program, offset=offset+page.Length, limit } } : null,
                guidance=partial?"Same-program partial matches. Check the contract before choosing a recipe.":"Add required inputs and the current inspected frame_id or view_id where needed to run the pinned recipe." };
        }
    }
}
