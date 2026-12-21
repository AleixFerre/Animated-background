using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

// The catalog's downloaded models (Assets/SceneEditor/Art, made by Tools/CatalogImport): a material whose alpha
// comes from a texture (leaves, petals) is cut out where that alpha is under half, instead of being drawn opaque
// with the texture's empty corners showing. Runs after URP's FBX material importer, which leaves it opaque.
sealed class SceneEditorArtMaterials : AssetPostprocessor
{
    public override uint GetVersion() => 1;
    public override int GetPostprocessOrder() => 10;

    void OnPreprocessMaterialDescription(MaterialDescription description, Material material, AnimationClip[] clips)
    {
        if (!assetPath.StartsWith("Assets/SceneEditor/Art/")) return;
        // Blender's FBX exporter writes a texture on the Principled BSDF's Alpha as TransparencyFactor.
        if (!description.TryGetProperty("TransparencyFactor", out TexturePropertyDescription _)) return;

        material.SetFloat("_Surface", 0f);
        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetFloat("_SrcBlend", (float)BlendMode.One);
        material.SetFloat("_DstBlend", (float)BlendMode.Zero);
        material.SetFloat("_ZWrite", 1f);
        material.SetOverrideTag("RenderType", "TransparentCutout");
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.5f);
        material.EnableKeyword("_ALPHATEST_ON");
        material.renderQueue = (int)RenderQueue.AlphaTest;
    }
}
