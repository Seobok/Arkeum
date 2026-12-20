// [UNITY-SKILL:SPRITEATLAS]
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;

namespace Arkeum.Production.Editor
{
    public sealed class HubAtlasBuild : IPreprocessBuildWithReport
    {
        private const string Root = "Assets/Arkeum/Sprites/ChiljeongHub/";
        private const string Path = Root + "HubTiles.spriteatlasv2";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) => EnsureAtlas();

        public static void EnsureAtlas()
        {
            if (EditorSettings.spritePackerMode != SpritePackerMode.SpriteAtlasV2)
                EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            if (EditorSettings.spritePackerMode != SpritePackerMode.SpriteAtlasV2)
                throw new BuildFailedException("Hub tiles require Sprite Atlas V2.");

            // A folder reference automatically includes new sprites without rewriting the atlas.
            var folder = AssetDatabase.LoadAssetAtPath<DefaultAsset>(Root + "Tiles");
            if (folder == null) throw new BuildFailedException("Missing hub tiles folder.");
            if (!File.Exists(Path))
            {
                var atlas = new SpriteAtlasAsset();
                atlas.Add(new Object[] { folder });
                SpriteAtlasAsset.Save(atlas, Path);
                AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
            }

            var importer = AssetImporter.GetAtPath(Path) as SpriteAtlasImporter;
            if (importer == null) throw new BuildFailedException("Cannot import " + Path);
            var texture = importer.textureSettings;
            var packing = importer.packingSettings;
            var defaults = importer.GetPlatformSettings("DefaultTexturePlatform");
            if (texture.filterMode == FilterMode.Point && !texture.generateMipMaps &&
                !packing.enableRotation && !packing.enableTightPacking && packing.padding == 4 &&
                defaults.textureCompression == TextureImporterCompression.Uncompressed && importer.includeInBuild)
                return;

            texture.filterMode = FilterMode.Point;
            texture.generateMipMaps = false;
            importer.textureSettings = texture;
            packing.enableRotation = false;
            packing.enableTightPacking = false;
            packing.padding = 4;
            importer.packingSettings = packing;
            defaults.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformSettings(defaults);
            importer.includeInBuild = true;
            importer.SaveAndReimport();
        }
    }
}
