using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Core.Combat;

namespace Core.Setup
{
    public enum NationId
    {
        // Militants (3)
        Rome,
        Mongolia,
        Prussia,

        // Zealots (3)
        Spain,
        Byzantium,
        Arabia,

        // Guilds (3)
        Venice,
        Netherlands,
        Portugal,

        // Guerrillas (3)
        Celts,
        Ethiopia,
        Vietnam
    }

    public sealed record NationDefinition(
        NationId Id,
        string DisplayName,
        FactionType Faction,
        float PrimaryR,
        float PrimaryG,
        float PrimaryB,
        float SecondaryR,
        float SecondaryG,
        float SecondaryB,
        IReadOnlyList<string> SettlementNames)
    {
        public string CapitalName => SettlementNames[0];
    }

    public static class NationCatalog
    {
        private static readonly List<NationDefinition> Definitions = new();
        private static readonly Dictionary<NationId, NationDefinition> ById = new();
        private static bool _loaded;

        public static IReadOnlyList<NationDefinition> All
        {
            get
            {
                EnsureLoaded();
                return Definitions;
            }
        }

        public static NationDefinition Get(NationId id)
        {
            EnsureLoaded();
            return ById[id];
        }

        public static IReadOnlyList<NationDefinition> ForFaction(FactionType faction)
        {
            EnsureLoaded();
            var list = new List<NationDefinition>(3);
            for (int i = 0; i < Definitions.Count; i++)
            {
                if (Definitions[i].Faction == faction) list.Add(Definitions[i]);
            }

            return list;
        }

        public static NationId DefaultForFaction(FactionType faction, int occurrenceIndex = 0)
        {
            var list = ForFaction(faction);
            int idx = Math.Abs(occurrenceIndex) % list.Count;
            return list[idx].Id;
        }

        public static string PickRandomSettlementName(
            NationId nationId,
            ISet<string> alreadyUsedNames,
            Random rng)
        {
            var def = Get(nationId);
            var candidates = new List<string>(def.SettlementNames.Count);
            for (int i = 1; i < def.SettlementNames.Count; i++)
            {
                string name = def.SettlementNames[i];
                if (alreadyUsedNames == null || !alreadyUsedNames.Contains(name))
                {
                    candidates.Add(name);
                }
            }

            if (candidates.Count == 0)
            {
                for (int i = 1; i < def.SettlementNames.Count; i++)
                {
                    candidates.Add(def.SettlementNames[i]);
                }
            }

            string picked = candidates[(rng ?? new Random()).Next(candidates.Count)];
            alreadyUsedNames?.Add(picked);
            return picked;
        }

        public static void Register(IReadOnlyList<NationDefinition> definitions)
        {
            if (definitions == null || definitions.Count == 0)
            {
                throw new ArgumentException("Nation definitions cannot be empty.", nameof(definitions));
            }

            Definitions.Clear();
            ById.Clear();
            for (int i = 0; i < definitions.Count; i++)
            {
                Definitions.Add(definitions[i]);
                ById[definitions[i].Id] = definitions[i];
            }

            _loaded = true;
        }

        public static void LoadFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("Nation catalog JSON cannot be empty.", nameof(json));
            }

            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null || !root.TryGetValue("nations", out var nationsObj) || nationsObj is not List<object> list)
            {
                throw new InvalidDataException("Invalid NationCatalog JSON: missing 'nations' array.");
            }

            var parsed = new List<NationDefinition>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is not Dictionary<string, object> entry) continue;

                var id = (NationId)Enum.Parse(typeof(NationId), Convert.ToString(entry["id"], CultureInfo.InvariantCulture));
                string displayName = Convert.ToString(entry["displayName"], CultureInfo.InvariantCulture);
                var faction = (FactionType)Enum.Parse(typeof(FactionType), Convert.ToString(entry["faction"], CultureInfo.InvariantCulture));

                var primary = (List<object>)entry["primary"];
                var secondary = (List<object>)entry["secondary"];
                var rawSettlements = (List<object>)entry["settlements"];
                var settlements = new string[rawSettlements.Count];
                for (int s = 0; s < rawSettlements.Count; s++)
                {
                    settlements[s] = Convert.ToString(rawSettlements[s], CultureInfo.InvariantCulture);
                }

                parsed.Add(new NationDefinition(
                    id,
                    displayName,
                    faction,
                    Convert.ToSingle(primary[0], CultureInfo.InvariantCulture),
                    Convert.ToSingle(primary[1], CultureInfo.InvariantCulture),
                    Convert.ToSingle(primary[2], CultureInfo.InvariantCulture),
                    Convert.ToSingle(secondary[0], CultureInfo.InvariantCulture),
                    Convert.ToSingle(secondary[1], CultureInfo.InvariantCulture),
                    Convert.ToSingle(secondary[2], CultureInfo.InvariantCulture),
                    settlements));
            }

            Register(parsed);
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;

            string path = FindCatalogJsonPath();
            if (path == null)
            {
                throw new FileNotFoundException(
                    "Could not locate Assets/Resources/Config/NationCatalog.json. Load it via NationCatalog.LoadFromJson or NationCatalogAsset.");
            }

            LoadFromJson(File.ReadAllText(path));
        }

        private static string FindCatalogJsonPath()
        {
            var candidates = new[]
            {
                Directory.GetCurrentDirectory(),
                AppDomain.CurrentDomain.BaseDirectory
            };

            for (int c = 0; c < candidates.Length; c++)
            {
                string dir = candidates[c];
                while (!string.IsNullOrEmpty(dir))
                {
                    string path = Path.Combine(dir, "Assets", "Resources", "Config", "NationCatalog.json");
                    if (File.Exists(path)) return path;
                    dir = Path.GetDirectoryName(dir);
                }
            }

            return null;
        }

        private sealed class MiniJson
        {
            private readonly string _json;
            private int _index;

            private MiniJson(string json) => _json = json;

            public static object Parse(string json) => new MiniJson(json).ParseValue();

            private object ParseValue()
            {
                SkipWhitespace();
                if (_index >= _json.Length) return null;

                char ch = _json[_index];
                return ch switch
                {
                    '{' => ParseObject(),
                    '[' => ParseArray(),
                    '"' => ParseString(),
                    't' or 'f' => ParseBool(),
                    'n' => ParseNull(),
                    _ => ParseNumber()
                };
            }

            private Dictionary<string, object> ParseObject()
            {
                var dict = new Dictionary<string, object>();
                _index++; // '{'
                while (true)
                {
                    SkipWhitespace();
                    if (_index >= _json.Length) break;
                    if (_json[_index] == '}') { _index++; break; }
                    if (_json[_index] == ',') { _index++; continue; }

                    string key = ParseString();
                    SkipWhitespace();
                    if (_index < _json.Length && _json[_index] == ':') _index++;
                    dict[key] = ParseValue();
                }

                return dict;
            }

            private List<object> ParseArray()
            {
                var list = new List<object>();
                _index++; // '['
                while (true)
                {
                    SkipWhitespace();
                    if (_index >= _json.Length) break;
                    if (_json[_index] == ']') { _index++; break; }
                    if (_json[_index] == ',') { _index++; continue; }
                    list.Add(ParseValue());
                }

                return list;
            }

            private string ParseString()
            {
                _index++; // '"'
                var sb = new StringBuilder();
                while (_index < _json.Length)
                {
                    char c = _json[_index++];
                    if (c == '"') break;
                    if (c == '\\' && _index < _json.Length)
                    {
                        char esc = _json[_index++];
                        sb.Append(esc switch
                        {
                            '"' => '"',
                            '\\' => '\\',
                            '/' => '/',
                            'b' => '\b',
                            'f' => '\f',
                            'n' => '\n',
                            'r' => '\r',
                            't' => '\t',
                            _ => esc
                        });
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            private object ParseNumber()
            {
                int start = _index;
                while (_index < _json.Length)
                {
                    char c = _json[_index];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                    {
                        _index++;
                    }
                    else
                    {
                        break;
                    }
                }

                string token = _json.Substring(start, _index - start);
                return double.Parse(token, CultureInfo.InvariantCulture);
            }

            private object ParseBool()
            {
                if (_json.IndexOf("true", _index, StringComparison.Ordinal) == _index)
                {
                    _index += 4;
                    return true;
                }

                _index += 5;
                return false;
            }

            private object ParseNull()
            {
                _index += 4;
                return null;
            }

            private void SkipWhitespace()
            {
                while (_index < _json.Length && char.IsWhiteSpace(_json[_index])) _index++;
            }
        }
    }
}
