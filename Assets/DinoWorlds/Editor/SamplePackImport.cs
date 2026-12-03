using UnityEditor;

namespace DinoWorlds.EditorTools
{
    /// <summary>Import settings for the reboot sample pack: static meshes, crisp UI card art.</summary>
    public sealed class SamplePackImport : AssetPostprocessor
    {
        public override uint GetVersion() => 3;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/DinoWorlds/Art/Models/")) return;
            var m = (ModelImporter)assetImporter;
            m.importAnimation = false;
            m.animationType = ModelImporterAnimationType.None;
            m.importCameras = false;
            m.importLights = false;
            m.addCollider = false;
            m.isReadable = false;
            m.globalScale = 1f;
            m.useFileScale = true;
            m.bakeAxisConversion = true;   // Y-up mesh with an identity root, so instances stand upright
            m.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/DinoWorlds/Art/UI/")) return;
            var t = (TextureImporter)assetImporter;
            t.textureType = TextureImporterType.Default;
            t.npotScale = TextureImporterNPOTScale.None;
            t.mipmapEnabled = false;
            t.alphaIsTransparency = true;
            t.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            t.textureCompression = TextureImporterCompression.Uncompressed;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/DinoWorlds/Audio/")) return;
            var a = (AudioImporter)assetImporter;
            a.loadInBackground = false; // background-loaded loops log "length of sound not loaded" warnings on WebGL
        }
    }
}
