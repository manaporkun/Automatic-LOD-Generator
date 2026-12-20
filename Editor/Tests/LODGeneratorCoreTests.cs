using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Plugins.AutoLODGenerator.Editor.Tests
{
    /// <summary>
    /// Unit tests for LODGeneratorCore functionality.
    /// </summary>
    public class LODGeneratorCoreTests
    {
        private readonly List<Object> _objectsToCleanup = new List<Object>();
        private readonly List<string> _assetFoldersToCleanup = new List<string>();

        [TearDown]
        public void TearDown()
        {
            for (var i = _objectsToCleanup.Count - 1; i >= 0; i--)
            {
                var obj = _objectsToCleanup[i];
                if (obj != null && !AssetDatabase.Contains(obj))
                {
                    Object.DestroyImmediate(obj);
                }
            }
            _objectsToCleanup.Clear();

            var deletedAnyFolder = false;
            for (var i = _assetFoldersToCleanup.Count - 1; i >= 0; i--)
            {
                var folder = _assetFoldersToCleanup[i];
                if (string.IsNullOrEmpty(folder))
                {
                    continue;
                }

                if (AssetDatabase.DeleteAsset(folder))
                {
                    deletedAnyFolder = true;
                }
                else if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                    var metaPath = folder + ".meta";
                    if (File.Exists(metaPath))
                    {
                        File.Delete(metaPath);
                    }
                    deletedAnyFolder = true;
                }
            }
            _assetFoldersToCleanup.Clear();

            if (deletedAnyFolder)
            {
                AssetDatabase.Refresh();
            }
        }
        [Test]
        public void EstimateVertexCount_WithFullQuality_ReturnsOriginalCount()
        {
            const int originalCount = 1000;
            var estimated = LODGeneratorCore.EstimateVertexCount(originalCount, 1.0f);
            
            Assert.AreEqual(originalCount, estimated);
        }

        [Test]
        public void EstimateVertexCount_WithHalfQuality_ReturnsHalfCount()
        {
            const int originalCount = 1000;
            var estimated = LODGeneratorCore.EstimateVertexCount(originalCount, 0.5f);
            
            Assert.AreEqual(500, estimated);
        }

        [Test]
        public void EstimateVertexCount_WithZeroQuality_ReturnsMinimumCount()
        {
            const int originalCount = 1000;
            var estimated = LODGeneratorCore.EstimateVertexCount(originalCount, 0f);
            
            // Should return at least 3 vertices (minimum for a triangle)
            Assert.GreaterOrEqual(estimated, 3);
        }

        [Test]
        public void GetMeshRendererType_WithNullObject_ReturnsNone()
        {
            var result = LODGeneratorCore.GetMeshRendererType(null);
            
            Assert.AreEqual(MeshRendererType.None, result);
        }

        [Test]
        public void ValidateForLODGeneration_WithNullObject_ReturnsFalse()
        {
            var isValid = LODGeneratorCore.ValidateForLODGeneration(null, out var errorMessage);
            
            Assert.IsFalse(isValid);
            Assert.IsNotNull(errorMessage);
            StringAssert.Contains("null", errorMessage.ToLower());
        }

        [Test]
        public void ValidateForLODGeneration_WithEmptyGameObject_ReturnsFalse()
        {
            var go = new GameObject("TestEmpty");
            
            var isValid = LODGeneratorCore.ValidateForLODGeneration(go, out var errorMessage);
            
            Assert.IsFalse(isValid);
            Assert.IsNotNull(errorMessage);
            
            Object.DestroyImmediate(go);
        }

        [Test]
        public void ValidateForLODGeneration_WithMeshFilter_ReturnsTrue()
        {
            var go = new GameObject("TestMesh");
            go.AddComponent<MeshFilter>().sharedMesh = new Mesh();
            go.AddComponent<MeshRenderer>();
            
            var isValid = LODGeneratorCore.ValidateForLODGeneration(go, out var errorMessage);
            
            Assert.IsTrue(isValid);
            Assert.IsNull(errorMessage);
            
            Object.DestroyImmediate(go);
        }

        [Test]
        public void ValidateForLODGeneration_WithSkinnedMeshRenderer_ReturnsTrue()
        {
            var go = new GameObject("TestSkinnedMesh");
            var skinnedRenderer = go.AddComponent<SkinnedMeshRenderer>();
            skinnedRenderer.sharedMesh = new Mesh();
            
            var isValid = LODGeneratorCore.ValidateForLODGeneration(go, out var errorMessage);
            
            Assert.IsTrue(isValid);
            Assert.IsNull(errorMessage);
            
            Object.DestroyImmediate(go);
        }

        [Test]
        public void ValidateForLODGeneration_WithChildMeshRenderer_ReturnsTrue()
        {
            var mesh = new Mesh();
            var root = new GameObject("TestCompositeRoot");

            try
            {
                var child = new GameObject("MeshChild");
                child.transform.SetParent(root.transform);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                child.AddComponent<MeshRenderer>();

                var isValid = LODGeneratorCore.ValidateForLODGeneration(root, out var errorMessage);
                var rendererType = LODGeneratorCore.GetMeshRendererType(root);

                Assert.IsTrue(isValid);
                Assert.IsNull(errorMessage);
                Assert.AreEqual(MeshRendererType.Composite, rendererType);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void GetMeshStatistics_WithNullObject_ReturnsNegativeValues()
        {
            var (vertices, triangles, type) = LODGeneratorCore.GetMeshStatistics(null);
            
            Assert.AreEqual(-1, vertices);
            Assert.AreEqual(-1, triangles);
            Assert.AreEqual(MeshRendererType.None, type);
        }

        [Test]
        public void GetMeshStatistics_WithValidMesh_ReturnsCorrectValues()
        {
            var mesh = new Mesh();
            mesh.vertices = new Vector3[100];
            mesh.triangles = new int[99]; // 33 triangles
            
            var go = new GameObject("TestStats");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            
            var (vertices, triangles, type) = LODGeneratorCore.GetMeshStatistics(go);
            
            Assert.AreEqual(100, vertices);
            Assert.AreEqual(33, triangles);
            Assert.AreEqual(MeshRendererType.MeshRenderer, type);
            
            Object.DestroyImmediate(go);
        }

        [Test]
        public void GetMeshStatistics_WithCompositeMesh_ReturnsCombinedValues()
        {
            var meshA = new Mesh();
            meshA.vertices = new Vector3[6];
            meshA.triangles = new[] { 0, 1, 2, 3, 4, 5 };

            var meshB = new Mesh();
            meshB.vertices = new Vector3[3];
            meshB.triangles = new[] { 0, 1, 2 };

            var root = new GameObject("TestCompositeStats");

            try
            {
                var childA = new GameObject("MeshChildA");
                childA.transform.SetParent(root.transform);
                childA.AddComponent<MeshFilter>().sharedMesh = meshA;
                childA.AddComponent<MeshRenderer>();

                var childB = new GameObject("MeshChildB");
                childB.transform.SetParent(root.transform);
                childB.AddComponent<MeshFilter>().sharedMesh = meshB;
                childB.AddComponent<MeshRenderer>();

                var (vertices, triangles, type) = LODGeneratorCore.GetMeshStatistics(root);

                Assert.AreEqual(9, vertices);
                Assert.AreEqual(3, triangles);
                Assert.AreEqual(MeshRendererType.Composite, type);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
            }
        }

        [Test]
        public void GenerateLODGroup_SingleStaticMesh_CreatesHierarchyCopiesRendererSettingsAndSavesAssets()
        {
            var mesh = CreateGridMesh("StaticGrid");
            var material = CreateTestMaterial();
            var parent = TrackObject(new GameObject("TestParent"));
            var source = TrackObject(new GameObject("StaticProp"));
            source.transform.SetParent(parent.transform, false);
            source.transform.position = new Vector3(1f, 2f, 3f);
            source.transform.rotation = Quaternion.Euler(10f, 20f, 30f);
            source.transform.localScale = new Vector3(2f, 3f, 4f);

            source.AddComponent<MeshFilter>().sharedMesh = mesh;
            var sourceRenderer = source.AddComponent<MeshRenderer>();
            if (material != null)
            {
                sourceRenderer.sharedMaterials = new[] { material };
            }
            ConfigureCustomRendererSettings(sourceRenderer);

            var settings = CreateTestSettings(lodLevelCount: 3, includeCulledLevel: true);
            var saveRoot = CreateTempAssetFolder();

            var result = LODGeneratorCore.GenerateLODGroup(source, settings, saveMeshesToAssets: true, meshSavePath: saveRoot);
            TrackGenerationResult(result);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.IsNotNull(result.GeneratedLODGroup);
            Assert.AreEqual("StaticProp_LODGroup", result.GeneratedLODGroup.name);
            Assert.AreEqual(parent.transform, result.GeneratedLODGroup.transform.parent);
            Assert.AreEqual(source.transform.position, result.GeneratedLODGroup.transform.position);
            Assert.AreEqual(Vector3.one, result.GeneratedLODGroup.transform.localScale);

            var lodGroup = result.GeneratedLODGroup.GetComponent<LODGroup>();
            Assert.IsNotNull(lodGroup);
            var lods = lodGroup.GetLODs();
            Assert.AreEqual(4, lods.Length); // 3 LOD levels + 1 culled level
            Assert.AreEqual(0, lods[3].renderers.Length);

            Assert.AreEqual(3, result.GeneratedMeshes.Length);
            Assert.AreEqual(3, result.SavedMeshPaths.Length);
            Assert.IsNull(result.SavedMeshPaths[0]);

            for (var i = 0; i < 3; i++)
            {
                Assert.AreEqual(1, lods[i].renderers.Length);
                var lodRenderer = lods[i].renderers[0] as MeshRenderer;
                Assert.IsNotNull(lodRenderer);
                Assert.AreEqual($"StaticProp_LOD{i}", lodRenderer.gameObject.name);
                Assert.AreEqual(source.transform.localScale, lodRenderer.transform.localScale);
                AssertRendererSettingsCopied(sourceRenderer, lodRenderer);

                var lodFilter = lodRenderer.GetComponent<MeshFilter>();
                Assert.IsNotNull(lodFilter);
                Assert.AreEqual(result.GeneratedMeshes[i], lodFilter.sharedMesh);

                if (i > 0)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(result.SavedMeshPaths[i]));
                    Assert.IsTrue(AssetDatabase.Contains(result.GeneratedMeshes[i]));
                    Assert.AreEqual(
                        AssetDatabase.LoadAssetAtPath<Mesh>(result.SavedMeshPaths[i]),
                        result.GeneratedMeshes[i]);
                }
            }
        }

        [Test]
        public void GenerateLODGroup_SingleSkinnedMesh_CopiesSkinningAndRendererSettingsWithoutLocalBounds()
        {
            var mesh = CreateGridMesh("SkinnedGrid");
            var bone = TrackObject(new GameObject("RootBone")).transform;
            var source = TrackObject(new GameObject("SkinnedHero"));
            source.transform.localScale = new Vector3(1.5f, 1.5f, 1.5f);

            var sourceRenderer = source.AddComponent<SkinnedMeshRenderer>();
            sourceRenderer.sharedMesh = mesh;
            sourceRenderer.bones = new[] { bone };
            sourceRenderer.rootBone = bone;
            sourceRenderer.quality = SkinQuality.Bone2;
            sourceRenderer.updateWhenOffscreen = true;
            var customBounds = new Bounds(new Vector3(10f, 20f, 30f), new Vector3(40f, 50f, 60f));
            sourceRenderer.localBounds = customBounds;
            ConfigureCustomRendererSettings(sourceRenderer);

            var settings = CreateTestSettings(lodLevelCount: 2, includeCulledLevel: false);

            var result = LODGeneratorCore.GenerateLODGroup(source, settings, saveMeshesToAssets: false);
            TrackGenerationResult(result);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            var lods = result.GeneratedLODGroup.GetComponent<LODGroup>().GetLODs();
            Assert.AreEqual(2, lods.Length);

            for (var i = 0; i < 2; i++)
            {
                var lodRenderer = lods[i].renderers[0] as SkinnedMeshRenderer;
                Assert.IsNotNull(lodRenderer);
                Assert.AreEqual(sourceRenderer.bones, lodRenderer.bones);
                Assert.AreEqual(sourceRenderer.rootBone, lodRenderer.rootBone);
                Assert.AreEqual(sourceRenderer.quality, lodRenderer.quality);
                Assert.AreEqual(sourceRenderer.updateWhenOffscreen, lodRenderer.updateWhenOffscreen);
                AssertRendererSettingsCopied(sourceRenderer, lodRenderer);
                Assert.AreNotEqual(customBounds, lodRenderer.localBounds,
                    "Single-object LOD generation must preserve existing behavior and not copy localBounds.");
            }
        }

        [Test]
        public void GenerateLODGroup_CompositeHierarchy_MirrorsTransformsCopiesLocalBoundsAndSavesAssets()
        {
            var staticMesh = CreateGridMesh("CompositeStatic");
            var skinnedMesh = CreateGridMesh("CompositeSkinned");
            var bone = TrackObject(new GameObject("CompositeBone")).transform;

            var root = TrackObject(new GameObject("CompositeCharacter"));
            root.transform.position = new Vector3(5f, 0f, -2f);

            var staticChild = new GameObject("Armor");
            staticChild.transform.SetParent(root.transform, false);
            staticChild.transform.localPosition = new Vector3(0f, 1f, 0f);
            staticChild.AddComponent<MeshFilter>().sharedMesh = staticMesh;
            var sourceStaticRenderer = staticChild.AddComponent<MeshRenderer>();
            ConfigureCustomRendererSettings(sourceStaticRenderer);

            var nestedGroup = new GameObject("RigGroup");
            nestedGroup.transform.SetParent(root.transform, false);
            var skinnedChild = new GameObject("Body");
            skinnedChild.transform.SetParent(nestedGroup.transform, false);
            skinnedChild.transform.localPosition = new Vector3(0f, 2f, 0f);
            var sourceSkinnedRenderer = skinnedChild.AddComponent<SkinnedMeshRenderer>();
            sourceSkinnedRenderer.sharedMesh = skinnedMesh;
            sourceSkinnedRenderer.bones = new[] { bone };
            sourceSkinnedRenderer.rootBone = bone;
            sourceSkinnedRenderer.quality = SkinQuality.Bone2;
            sourceSkinnedRenderer.updateWhenOffscreen = true;
            var customBounds = new Bounds(new Vector3(10f, 20f, 30f), new Vector3(40f, 50f, 60f));
            sourceSkinnedRenderer.localBounds = customBounds;
            ConfigureCustomRendererSettings(sourceSkinnedRenderer);

            var settings = CreateTestSettings(lodLevelCount: 2, includeCulledLevel: true);
            var saveRoot = CreateTempAssetFolder();

            var result = LODGeneratorCore.GenerateLODGroup(root, settings, saveMeshesToAssets: true, meshSavePath: saveRoot);
            TrackGenerationResult(result);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual(4, result.GeneratedMeshes.Length); // 2 renderers x 2 LODs
            Assert.IsNotNull(result.SavedMeshPaths);
            Assert.AreEqual(2, result.SavedMeshPaths.Length); // LOD1 only for 2 renderers

            var lods = result.GeneratedLODGroup.GetComponent<LODGroup>().GetLODs();
            Assert.AreEqual(3, lods.Length); // 2 LODs + culled
            Assert.AreEqual(2, lods[0].renderers.Length);
            Assert.AreEqual(2, lods[1].renderers.Length);

            var lod1Static = lods[1].renderers[0] as MeshRenderer;
            var lod1Skinned = lods[1].renderers[1] as SkinnedMeshRenderer;
            Assert.IsNotNull(lod1Static);
            Assert.IsNotNull(lod1Skinned);

            Assert.AreEqual("Armor", lod1Static.gameObject.name);
            Assert.AreEqual(staticChild.transform.localPosition, lod1Static.transform.localPosition);
            AssertRendererSettingsCopied(sourceStaticRenderer, lod1Static);

            Assert.AreEqual("Body", lod1Skinned.gameObject.name);
            Assert.AreEqual("RigGroup", lod1Skinned.transform.parent.name);
            Assert.AreEqual(skinnedChild.transform.localPosition, lod1Skinned.transform.localPosition);
            AssertRendererSettingsCopied(sourceSkinnedRenderer, lod1Skinned);
            Assert.AreEqual(sourceSkinnedRenderer.bones, lod1Skinned.bones);
            Assert.AreEqual(sourceSkinnedRenderer.rootBone, lod1Skinned.rootBone);
            Assert.AreEqual(sourceSkinnedRenderer.quality, lod1Skinned.quality);
            Assert.AreEqual(sourceSkinnedRenderer.updateWhenOffscreen, lod1Skinned.updateWhenOffscreen);
            Assert.AreEqual(customBounds, lod1Skinned.localBounds,
                "Composite LOD generation must preserve localBounds copying.");

            foreach (var savedPath in result.SavedMeshPaths)
            {
                Assert.IsFalse(string.IsNullOrEmpty(savedPath));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Mesh>(savedPath));
            }
        }

        [Test]
        public void GenerateSimplifiedMesh_SingleStaticAndSkinned_PreservesSettingsAndLocalBoundsBehavior()
        {
            // Static mesh with asset saving
            var staticMesh = CreateGridMesh("SimpleStatic");
            var staticSource = TrackObject(new GameObject("SimpleBox"));
            staticSource.transform.position = new Vector3(2f, 3f, 4f);
            staticSource.transform.localScale = new Vector3(2f, 2f, 2f);
            staticSource.AddComponent<MeshFilter>().sharedMesh = staticMesh;
            var sourceStaticRenderer = staticSource.AddComponent<MeshRenderer>();
            ConfigureCustomRendererSettings(sourceStaticRenderer);

            var saveRoot = CreateTempAssetFolder();
            var staticResult = LODGeneratorCore.GenerateSimplifiedMesh(
                staticSource,
                0.5f,
                "_Low",
                saveMeshToAssets: true,
                meshSavePath: saveRoot);
            TrackGenerationResult(staticResult);

            Assert.IsTrue(staticResult.Success, staticResult.ErrorMessage);
            Assert.AreEqual("SimpleBox_Low", staticResult.GeneratedLODGroup.name);
            Assert.AreEqual(staticSource.transform.position, staticResult.GeneratedLODGroup.transform.position);
            Assert.AreEqual(staticSource.transform.localScale, staticResult.GeneratedLODGroup.transform.localScale);
            Assert.AreEqual(1, staticResult.SavedMeshPaths.Length);
            Assert.IsTrue(AssetDatabase.Contains(staticResult.GeneratedMeshes[0]));

            var simplifiedStaticRenderer = staticResult.GeneratedLODGroup.GetComponent<MeshRenderer>();
            Assert.IsNotNull(simplifiedStaticRenderer);
            AssertRendererSettingsCopied(sourceStaticRenderer, simplifiedStaticRenderer);
            Assert.AreEqual(staticResult.GeneratedMeshes[0], staticResult.GeneratedLODGroup.GetComponent<MeshFilter>().sharedMesh);

            // Skinned mesh without localBounds copying
            var skinnedMesh = CreateGridMesh("SimpleSkinned");
            var bone = TrackObject(new GameObject("SimpleBone")).transform;
            var skinnedSource = TrackObject(new GameObject("SimpleSkin"));
            var sourceSkinnedRenderer = skinnedSource.AddComponent<SkinnedMeshRenderer>();
            sourceSkinnedRenderer.sharedMesh = skinnedMesh;
            sourceSkinnedRenderer.bones = new[] { bone };
            sourceSkinnedRenderer.rootBone = bone;
            sourceSkinnedRenderer.quality = SkinQuality.Bone2;
            sourceSkinnedRenderer.updateWhenOffscreen = true;
            var customBounds = new Bounds(new Vector3(10f, 20f, 30f), new Vector3(40f, 50f, 60f));
            sourceSkinnedRenderer.localBounds = customBounds;
            ConfigureCustomRendererSettings(sourceSkinnedRenderer);

            var skinnedResult = LODGeneratorCore.GenerateSimplifiedMesh(skinnedSource, 0.5f);
            TrackGenerationResult(skinnedResult);

            Assert.IsTrue(skinnedResult.Success, skinnedResult.ErrorMessage);
            var simplifiedSkinnedRenderer = skinnedResult.GeneratedLODGroup.GetComponent<SkinnedMeshRenderer>();
            Assert.IsNotNull(simplifiedSkinnedRenderer);
            Assert.AreEqual(sourceSkinnedRenderer.bones, simplifiedSkinnedRenderer.bones);
            Assert.AreEqual(sourceSkinnedRenderer.rootBone, simplifiedSkinnedRenderer.rootBone);
            Assert.AreEqual(sourceSkinnedRenderer.quality, simplifiedSkinnedRenderer.quality);
            Assert.AreEqual(sourceSkinnedRenderer.updateWhenOffscreen, simplifiedSkinnedRenderer.updateWhenOffscreen);
            AssertRendererSettingsCopied(sourceSkinnedRenderer, simplifiedSkinnedRenderer);
            Assert.AreNotEqual(customBounds, simplifiedSkinnedRenderer.localBounds,
                "Single-object simplification must preserve existing behavior and not copy localBounds.");
        }

        [Test]
        public void GenerateSimplifiedMesh_CompositeHierarchy_CopiesLocalBoundsAndSavesAssets()
        {
            var staticMesh = CreateGridMesh("CompSimpleStatic");
            var skinnedMesh = CreateGridMesh("CompSimpleSkinned");
            var bone = TrackObject(new GameObject("CompSimpleBone")).transform;

            var root = TrackObject(new GameObject("CompositeProp"));
            var staticChild = new GameObject("Base");
            staticChild.transform.SetParent(root.transform, false);
            staticChild.AddComponent<MeshFilter>().sharedMesh = staticMesh;
            var sourceStaticRenderer = staticChild.AddComponent<MeshRenderer>();
            ConfigureCustomRendererSettings(sourceStaticRenderer);

            var skinnedChild = new GameObject("Flag");
            skinnedChild.transform.SetParent(root.transform, false);
            var sourceSkinnedRenderer = skinnedChild.AddComponent<SkinnedMeshRenderer>();
            sourceSkinnedRenderer.sharedMesh = skinnedMesh;
            sourceSkinnedRenderer.bones = new[] { bone };
            sourceSkinnedRenderer.rootBone = bone;
            sourceSkinnedRenderer.quality = SkinQuality.Bone2;
            sourceSkinnedRenderer.updateWhenOffscreen = true;
            var customBounds = new Bounds(new Vector3(10f, 20f, 30f), new Vector3(40f, 50f, 60f));
            sourceSkinnedRenderer.localBounds = customBounds;
            ConfigureCustomRendererSettings(sourceSkinnedRenderer);

            var saveRoot = CreateTempAssetFolder();
            var result = LODGeneratorCore.GenerateSimplifiedMesh(
                root,
                0.5f,
                "_Simplified",
                saveMeshToAssets: true,
                meshSavePath: saveRoot);
            TrackGenerationResult(result);

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.AreEqual("CompositeProp_Simplified", result.GeneratedLODGroup.name);
            Assert.AreEqual(2, result.GeneratedMeshes.Length);
            Assert.AreEqual(2, result.SavedMeshPaths.Length);

            var targetStatic = result.GeneratedLODGroup.transform.Find("Base")?.GetComponent<MeshRenderer>();
            var targetSkinned = result.GeneratedLODGroup.transform.Find("Flag")?.GetComponent<SkinnedMeshRenderer>();
            Assert.IsNotNull(targetStatic);
            Assert.IsNotNull(targetSkinned);

            AssertRendererSettingsCopied(sourceStaticRenderer, targetStatic);
            AssertRendererSettingsCopied(sourceSkinnedRenderer, targetSkinned);
            Assert.AreEqual(customBounds, targetSkinned.localBounds,
                "Composite simplification must preserve localBounds copying.");
            Assert.IsTrue(AssetDatabase.Contains(targetStatic.GetComponent<MeshFilter>().sharedMesh));
            Assert.IsTrue(AssetDatabase.Contains(targetSkinned.sharedMesh));
        }

        [Test]
        public void SaveLODMeshesToAssets_SavesAndReassignsUnsavedStaticAndSkinnedMeshes()
        {
            var saveRoot = CreateTempAssetFolder();

            // Static LOD group with unsaved meshes
            var staticSource = TrackObject(new GameObject("RetroStatic"));
            staticSource.AddComponent<MeshFilter>().sharedMesh = CreateGridMesh("RetroStaticMesh");
            staticSource.AddComponent<MeshRenderer>();
            var settings = CreateTestSettings(lodLevelCount: 2, includeCulledLevel: false);

            var staticResult = LODGeneratorCore.GenerateLODGroup(staticSource, settings, saveMeshesToAssets: false);
            TrackGenerationResult(staticResult);
            Assert.IsTrue(LODGeneratorCore.HasUnsavedMeshes(staticResult.GeneratedLODGroup));

            var staticPaths = LODGeneratorCore.SaveLODMeshesToAssets(staticResult.GeneratedLODGroup, saveRoot);
            Assert.AreEqual(2, staticPaths.Length);
            Assert.IsFalse(LODGeneratorCore.HasUnsavedMeshes(staticResult.GeneratedLODGroup));
            foreach (var lod in staticResult.GeneratedLODGroup.GetComponent<LODGroup>().GetLODs())
            {
                var filter = lod.renderers[0].GetComponent<MeshFilter>();
                Assert.IsTrue(AssetDatabase.Contains(filter.sharedMesh));
            }

            // Skinned LOD group with unsaved meshes
            var skinnedSource = TrackObject(new GameObject("RetroSkinned"));
            var sourceSkinned = skinnedSource.AddComponent<SkinnedMeshRenderer>();
            sourceSkinned.sharedMesh = CreateGridMesh("RetroSkinnedMesh");

            var skinnedResult = LODGeneratorCore.GenerateLODGroup(skinnedSource, settings, saveMeshesToAssets: false);
            TrackGenerationResult(skinnedResult);
            Assert.IsTrue(LODGeneratorCore.HasUnsavedMeshes(skinnedResult.GeneratedLODGroup));

            var skinnedPaths = LODGeneratorCore.SaveLODMeshesToAssets(skinnedResult.GeneratedLODGroup, saveRoot);
            Assert.AreEqual(2, skinnedPaths.Length);
            Assert.IsFalse(LODGeneratorCore.HasUnsavedMeshes(skinnedResult.GeneratedLODGroup));
            foreach (var lod in skinnedResult.GeneratedLODGroup.GetComponent<LODGroup>().GetLODs())
            {
                var renderer = (SkinnedMeshRenderer)lod.renderers[0];
                Assert.IsTrue(AssetDatabase.Contains(renderer.sharedMesh));
            }
        }

        [Test]
        public void SaveMeshAsset_ReplacesInvalidFilenameCharsWithoutTrimming()
        {
            var saveRoot = CreateTempAssetFolder();
            var mesh = CreateGridMesh("SanitizeSource");

            var invalidChar = '/';
            var rawName = $"  Mesh{invalidChar}Name  ";
            var expectedName = "  Mesh_Name  ";

            var savedPath = LODGeneratorCore.SaveMeshAsset(mesh, saveRoot, rawName);

            Assert.IsFalse(string.IsNullOrEmpty(savedPath));
            Assert.AreEqual($"{saveRoot}/{expectedName}.asset", savedPath);
            Assert.AreEqual(expectedName, mesh.name);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Mesh>(savedPath));
        }

        private T TrackObject<T>(T obj) where T : Object
        {
            if (obj != null)
            {
                _objectsToCleanup.Add(obj);
            }
            return obj;
        }

        private void TrackGenerationResult(LODGenerationResult result)
        {
            if (result == null)
            {
                return;
            }

            if (result.GeneratedLODGroup != null)
            {
                _objectsToCleanup.Add(result.GeneratedLODGroup);
            }

            if (result.GeneratedMeshes != null)
            {
                foreach (var mesh in result.GeneratedMeshes)
                {
                    if (mesh != null)
                    {
                        _objectsToCleanup.Add(mesh);
                    }
                }
            }
        }

        private string CreateTempAssetFolder()
        {
            var folderPath = $"Assets/AutoLODTestTemp_{Guid.NewGuid():N}";
            _assetFoldersToCleanup.Add(folderPath);
            return folderPath;
        }

        private Mesh CreateGridMesh(string meshName)
        {
            const int gridSize = 4;
            var vertsPerSide = gridSize + 1;
            var vertices = new Vector3[vertsPerSide * vertsPerSide];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];

            for (var y = 0; y < vertsPerSide; y++)
            {
                for (var x = 0; x < vertsPerSide; x++)
                {
                    var index = y * vertsPerSide + x;
                    vertices[index] = new Vector3(x, y, 0f);
                    normals[index] = Vector3.back;
                    uvs[index] = new Vector2((float)x / gridSize, (float)y / gridSize);
                }
            }

            var triangles = new int[gridSize * gridSize * 6];
            var t = 0;
            for (var y = 0; y < gridSize; y++)
            {
                for (var x = 0; x < gridSize; x++)
                {
                    var i0 = y * vertsPerSide + x;
                    var i1 = i0 + 1;
                    var i2 = i0 + vertsPerSide;
                    var i3 = i2 + 1;

                    triangles[t++] = i0;
                    triangles[t++] = i2;
                    triangles[t++] = i1;

                    triangles[t++] = i1;
                    triangles[t++] = i2;
                    triangles[t++] = i3;
                }
            }

            var mesh = new Mesh
            {
                name = meshName,
                vertices = vertices,
                normals = normals,
                uv = uvs,
                triangles = triangles
            };
            mesh.RecalculateBounds();
            return TrackObject(mesh);
        }

        private Material CreateTestMaterial()
        {
            var shader = Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Hidden/InternalErrorShader");
            return shader != null ? TrackObject(new Material(shader)) : null;
        }

        private static LODGeneratorSettings CreateTestSettings(int lodLevelCount, bool includeCulledLevel)
        {
            return new LODGeneratorSettings
            {
                lodLevelCount = lodLevelCount,
                qualityFactors = new[] { 1.0f, 0.5f, 0.25f, 0.1f, 0.05f, 0.02f },
                screenTransitionHeights = new[] { 0.6f, 0.3f, 0.15f, 0.05f, 0.02f, 0.01f },
                includeCulledLevel = includeCulledLevel,
                culledTransitionHeight = 0.01f
            };
        }

        private static void ConfigureCustomRendererSettings(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static void AssertRendererSettingsCopied(Renderer expected, Renderer actual)
        {
            Assert.AreEqual(expected.shadowCastingMode, actual.shadowCastingMode);
            Assert.AreEqual(expected.receiveShadows, actual.receiveShadows);
            Assert.AreEqual(expected.lightProbeUsage, actual.lightProbeUsage);
            Assert.AreEqual(expected.reflectionProbeUsage, actual.reflectionProbeUsage);
        }
    }

    /// <summary>
    /// Tests for result data classes.
    /// </summary>
    public class LODGenerationResultTests
    {
        [Test]
        public void GetTotalReduction_WithValidData_ReturnsCorrectPercentage()
        {
            var result = new LODGenerationResult
            {
                OriginalVertexCount = 1000,
                LODVertexCounts = new[] { 1000, 500, 250 }
            };
            
            var reduction = result.GetTotalReduction();
            
            // 1000 -> 250 is 75% reduction
            Assert.AreEqual(0.75f, reduction, 0.001f);
        }

        [Test]
        public void GetTotalReduction_WithZeroOriginal_ReturnsZero()
        {
            var result = new LODGenerationResult
            {
                OriginalVertexCount = 0,
                LODVertexCounts = new[] { 0 }
            };
            
            var reduction = result.GetTotalReduction();
            
            Assert.AreEqual(0f, reduction);
        }

        [Test]
        public void GetTotalReduction_WithNullLODCounts_ReturnsZero()
        {
            var result = new LODGenerationResult
            {
                OriginalVertexCount = 1000,
                LODVertexCounts = null
            };
            
            var reduction = result.GetTotalReduction();
            
            Assert.AreEqual(0f, reduction);
        }
    }

    /// <summary>
    /// Tests for batch processing results.
    /// </summary>
    public class BatchProcessingResultTests
    {
        [Test]
        public void AllSucceeded_WithNoFailures_ReturnsTrue()
        {
            var result = new BatchProcessingResult
            {
                TotalObjects = 3,
                SuccessCount = 3,
                FailureCount = 0
            };
            
            Assert.IsTrue(result.AllSucceeded);
        }

        [Test]
        public void AllSucceeded_WithFailures_ReturnsFalse()
        {
            var result = new BatchProcessingResult
            {
                TotalObjects = 3,
                SuccessCount = 2,
                FailureCount = 1
            };
            
            Assert.IsFalse(result.AllSucceeded);
        }
    }
}
