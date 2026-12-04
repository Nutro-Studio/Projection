using System;
using System.Collections.Generic;
using Core.Combat;
using Core.Setup;
using UnityEngine;

namespace Presentation.Config
{
    [Serializable]
    public sealed class NationAssetEntry
    {
        public NationId id;
        public string displayName;
        public FactionType faction;
        public Color primaryColor = Color.white;
        public Color secondaryColor = Color.black;
        public string[] settlementNames = Array.Empty<string>();
    }

    [CreateAssetMenu(fileName = "NationCatalog", menuName = "Projection/Nation Catalog")]
    public sealed class NationCatalogAsset : ScriptableObject
    {
        public NationAssetEntry[] nations = Array.Empty<NationAssetEntry>();

        public List<NationDefinition> ToCoreDefinitions()
        {
            var list = new List<NationDefinition>(nations.Length);
            for (int i = 0; i < nations.Length; i++)
            {
                var n = nations[i];
                list.Add(new NationDefinition(
                    n.id,
                    n.displayName,
                    n.faction,
                    n.primaryColor.r,
                    n.primaryColor.g,
                    n.primaryColor.b,
                    n.secondaryColor.r,
                    n.secondaryColor.g,
                    n.secondaryColor.b,
                    n.settlementNames));
            }

            return list;
        }
    }

    public static class NationCatalogLoader
    {
        public static void EnsureLoaded()
        {
            var asset = Resources.Load<NationCatalogAsset>("Config/NationCatalog");
            if (asset != null && asset.nations != null && asset.nations.Length > 0)
            {
                NationCatalog.Register(asset.ToCoreDefinitions());
                return;
            }

            var jsonAsset = Resources.Load<TextAsset>("Config/NationCatalog");
            if (jsonAsset != null && !string.IsNullOrWhiteSpace(jsonAsset.text))
            {
                NationCatalog.LoadFromJson(jsonAsset.text);
            }
        }
    }
}
