using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Bumbua.EditorTools
{
    /// <summary>
    /// Unity only builds LODGroups automatically at the root of a model. The converted Poly Haven kits hold one
    /// LOD set per module (Module/Module_LOD0..2), so every module gets its own LODGroup here.
    /// </summary>
    class ThirdPartyLods : AssetPostprocessor
    {
        static readonly float[] Heights = { .1f, .03f, .006f };

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.Replace(System.IO.Path.DirectorySeparatorChar, '/').StartsWith("Assets/Game/Art/ThirdParty/")) return;
            var automatic = root.GetComponent<LODGroup>();
            bool perModule = false;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root.transform) continue;
                var levels = new List<Renderer[]>();
                for (int i = 0; i < Heights.Length; i++)
                {
                    var child = t.Find($"{t.name}_LOD{i}");
                    if (child == null) break;
                    levels.Add(child.GetComponentsInChildren<Renderer>(true));
                }
                if (levels.Count < 2 || t.GetComponent<LODGroup>() != null) continue;
                var lods = new LOD[levels.Count];
                for (int i = 0; i < lods.Length; i++)
                    lods[i] = new LOD(i == lods.Length - 1 ? Heights[Heights.Length - 1] : Heights[i], levels[i]);
                var group = t.gameObject.AddComponent<LODGroup>();
                group.SetLODs(lods);
                group.fadeMode = LODFadeMode.CrossFade;
                group.animateCrossFading = true;
                group.RecalculateBounds();
                perModule = true;
            }
            // Unity's own root group would claim every module's renderers a second time.
            if (perModule && automatic != null) Object.DestroyImmediate(automatic);
        }
    }
}
