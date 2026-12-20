using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Imágenes de la marca (Resources/Brand, p. ej. el nombre "Vivistage" que enseña
/// <see cref="ControlMenu"/>): sin comprimir, sin mipmaps, sRGB y con transparencia, para que
/// el texto se vea nítido y sin bordes oscuros.
/// </summary>
public sealed class BrandImport : AssetPostprocessor
{
    public const string Folder = "Assets/Shared/Resources/Brand";

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Folder + "/", StringComparison.Ordinal)) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.wrapMode = TextureWrapMode.Clamp;
    }
}
