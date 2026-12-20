using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Plugins.AutoLODGenerator.Editor.Tests
{
    /// <summary>
    /// Unit tests for LODGeneratorCore functionality.
    /// </summary>
    public class LODGeneratorCoreTests
    {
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

    /// <summary>
    /// EditMode tests for batched AssetDatabase edits, deferred saves, and CreateFolder directory creation.
    /// </summary>
    public class LODGeneratorAssetBatchingTests
    {
        private string _testAssetRoot;
        private readonly List<Object> _objectsToDestroy = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            _testAssetRoot = $"Assets/AutoLODGenerator_BatchTests_{Guid.NewGuid():N}";
        }

        [TearDown]
        public void TearDown()
        {
            for (var i = _objectsToDestroy.Count - 1; i >= 0; i--)
            {
                if (_objectsToDestroy[i] != null)
                {
                    Object.DestroyImmediate(_objectsToDestroy[i]);
                }
            }

            _objectsToDestroy.Clear();

            if (!string.IsNullOrEmpty(_testAssetRoot) && AssetDatabase.IsValidFolder(_testAssetRoot))
            {
                AssetDatabase.DeleteAsset(_testAssetRoot);
            }
        }

        private Mesh CreateTestMesh(string name = "TestMesh")
        {
            var mesh = new Mesh
            {
                name = name,
                vertices = new[]
                {
                    new Vector3(0f, 0f, 0f),
                    new Vector3(1f, 0f, 0f),
                    new Vector3(0f, 1f, 0f),
                    new Vector3(1f, 1f, 0f)
                },
                triangles = new[] { 0, 1, 2, 2, 1, 3 }
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _objectsToDestroy.Add(mesh);
            return mesh;
        }

        private GameObject CreateStaticMeshObject(string name)
        {
            var go = new GameObject(name);
            var mesh = CreateTestMesh($"{name}_Mesh");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            _objectsToDestroy.Add(go);
            return go;
        }

        private GameObject CreateCompositeMeshObject(string name, int childCount)
        {
            var root = new GameObject(name);
            _objectsToDestroy.Add(root);

            for (var i = 0; i < childCount; i++)
            {
                var child = new GameObject($"Part{i}");
                child.transform.SetParent(root.transform);
                child.AddComponent<MeshFilter>().sharedMesh = CreateTestMesh($"{name}_Part{i}_Mesh");
                child.AddComponent<MeshRenderer>();
            }

            return root;
        }

        [Test]
        public void EnsureDirectoryExists_CreatesNestedFoldersUnderAssets()
        {
            var nestedPath = $"{_testAssetRoot}/Level1/Level2/TargetObject";

            LODGeneratorCore.EnsureDirectoryExists(nestedPath);

            Assert.IsTrue(AssetDatabase.IsValidFolder(_testAssetRoot));
            Assert.IsTrue(AssetDatabase.IsValidFolder($"{_testAssetRoot}/Level1"));
            Assert.IsTrue(AssetDatabase.IsValidFolder($"{_testAssetRoot}/Level1/Level2"));
            Assert.IsTrue(AssetDatabase.IsValidFolder(nestedPath));

            // Backslash normalization and idempotent repeated call should succeed cleanly.
            LODGeneratorCore.EnsureDirectoryExists(nestedPath.Replace('/', '\\') + "\\");
            Assert.IsTrue(AssetDatabase.IsValidFolder(nestedPath));
        }

        [Test]
        public void BeginAssetBatchScope_RefCountsNestedScopes_AndRecoversOnException()
        {
            Assert.AreEqual(0, LODGeneratorCore.AssetEditingDepth);

            Assert.Throws<InvalidOperationException>(() =>
            {
                using (LODGeneratorCore.BeginAssetBatchScope())
                {
                    Assert.AreEqual(1, LODGeneratorCore.AssetEditingDepth);

                    using (LODGeneratorCore.BeginAssetBatchScope())
                    {
                        Assert.AreEqual(2, LODGeneratorCore.AssetEditingDepth);
                        throw new InvalidOperationException("Simulated failure inside nested batch scope");
                    }
                }
            });

            Assert.AreEqual(0, LODGeneratorCore.AssetEditingDepth);
        }

        [Test]
        public void BeginDeferredAssetSaveScope_DefersFlushUntilDispose_AndRecoversOnException()
        {
            Assert.AreEqual(0, LODGeneratorCore.DeferredSaveDepth);
            Assert.IsFalse(LODGeneratorCore.HasPendingAssetSaves);

            var mesh = CreateTestMesh("DeferredMesh");

            Assert.Throws<InvalidOperationException>(() =>
            {
                using (LODGeneratorCore.BeginDeferredAssetSaveScope())
                {
                    Assert.AreEqual(1, LODGeneratorCore.DeferredSaveDepth);

                    using (LODGeneratorCore.BeginAssetBatchScope())
                    {
                        var savedPath = LODGeneratorCore.SaveMeshAsset(mesh, _testAssetRoot, "DeferredMesh");
                        Assert.IsNotNull(savedPath);
                        Assert.IsTrue(LODGeneratorCore.HasPendingAssetSaves);
                    }

                    // AssetEditingDepth exited, but DeferredSaveDepth is still active so save remains deferred.
                    Assert.AreEqual(0, LODGeneratorCore.AssetEditingDepth);
                    Assert.IsTrue(LODGeneratorCore.HasPendingAssetSaves);

                    throw new InvalidOperationException("Simulated abort during deferred save scope");
                }
            });

            Assert.AreEqual(0, LODGeneratorCore.DeferredSaveDepth);
            Assert.AreEqual(0, LODGeneratorCore.AssetEditingDepth);
            Assert.IsFalse(LODGeneratorCore.HasPendingAssetSaves);
            Assert.IsTrue(AssetDatabase.Contains(mesh));
        }

        [Test]
        public void SaveMeshAsset_OutsideBatchScope_FlushesImmediately()
        {
            var mesh = CreateTestMesh("StandaloneMesh");

            var savedPath = LODGeneratorCore.SaveMeshAsset(mesh, _testAssetRoot, "StandaloneMesh");

            Assert.AreEqual($"{_testAssetRoot}/StandaloneMesh.asset", savedPath);
            Assert.IsTrue(AssetDatabase.Contains(mesh));
            Assert.AreEqual(0, LODGeneratorCore.AssetEditingDepth);
            Assert.IsFalse(LODGeneratorCore.HasPendingAssetSaves);
        }

        [Test]
        public void GenerateLODGroup_WithSaveMeshesToAssets_SavesExpectedPathsAndBindsRenderers()
        {
            var source = CreateStaticMeshObject("SingleProp");
            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(LODPreset.Balanced);
            settings.lodLevelCount = 3;

            var result = LODGeneratorCore.GenerateLODGroup(source, settings, true, _testAssetRoot);
            if (result.GeneratedLODGroup != null)
            {
                _objectsToDestroy.Add(result.GeneratedLODGroup);
            }

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.IsNotNull(result.SavedMeshPaths);
            Assert.AreEqual(3, result.SavedMeshPaths.Length);
            Assert.IsNull(result.SavedMeshPaths[0]);
            Assert.AreEqual($"{_testAssetRoot}/SingleProp/SingleProp_LOD1.asset", result.SavedMeshPaths[1]);
            Assert.AreEqual($"{_testAssetRoot}/SingleProp/SingleProp_LOD2.asset", result.SavedMeshPaths[2]);

            var lods = result.GeneratedLODGroup.GetComponent<LODGroup>().GetLODs();
            for (var i = 1; i < settings.lodLevelCount; i++)
            {
                var lodMesh = result.GeneratedMeshes[i];
                Assert.IsNotNull(lodMesh);
                Assert.IsTrue(AssetDatabase.Contains(lodMesh));

                var meshFilter = lods[i].renderers[0].GetComponent<MeshFilter>();
                Assert.AreSame(lodMesh, meshFilter.sharedMesh);
            }

            Assert.AreEqual(0, LODGeneratorCore.AssetEditingDepth);
            Assert.IsFalse(LODGeneratorCore.HasPendingAssetSaves);
        }

        [Test]
        public void GenerateLODGroup_CompositeWithSaveMeshesToAssets_SavesExpectedPathsAndBindsRenderers()
        {
            var composite = CreateCompositeMeshObject("CompositeProp", 2);
            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(LODPreset.Balanced);
            settings.lodLevelCount = 3;

            var result = LODGeneratorCore.GenerateLODGroup(composite, settings, true, _testAssetRoot);
            if (result.GeneratedLODGroup != null)
            {
                _objectsToDestroy.Add(result.GeneratedLODGroup);
            }

            Assert.IsTrue(result.Success, result.ErrorMessage);
            Assert.IsNotNull(result.SavedMeshPaths);
            CollectionAssert.AreEqual(
                new[]
                {
                    $"{_testAssetRoot}/CompositeProp/CompositeProp_Part0_LOD1.asset",
                    $"{_testAssetRoot}/CompositeProp/CompositeProp_Part1_LOD1.asset",
                    $"{_testAssetRoot}/CompositeProp/CompositeProp_Part0_LOD2.asset",
                    $"{_testAssetRoot}/CompositeProp/CompositeProp_Part1_LOD2.asset"
                },
                result.SavedMeshPaths);

            var lods = result.GeneratedLODGroup.GetComponent<LODGroup>().GetLODs();
            for (var level = 1; level < settings.lodLevelCount; level++)
            {
                foreach (var renderer in lods[level].renderers)
                {
                    var sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    Assert.IsNotNull(sharedMesh);
                    Assert.IsTrue(AssetDatabase.Contains(sharedMesh));
                }
            }

            Assert.AreEqual(0, LODGeneratorCore.AssetEditingDepth);
            Assert.IsFalse(LODGeneratorCore.HasPendingAssetSaves);
        }

        [Test]
        public void GenerateSimplifiedMesh_SingleAndComposite_SavesExpectedPathsAndBindsMeshes()
        {
            var single = CreateStaticMeshObject("SimpleProp");
            var singleResult = LODGeneratorCore.GenerateSimplifiedMesh(single, 0.5f, "_Simp", true, _testAssetRoot);
            if (singleResult.GeneratedLODGroup != null)
            {
                _objectsToDestroy.Add(singleResult.GeneratedLODGroup);
            }

            Assert.IsTrue(singleResult.Success, singleResult.ErrorMessage);
            CollectionAssert.AreEqual(
                new[] { $"{_testAssetRoot}/SimpleProp/SimpleProp_Simp.asset" },
                singleResult.SavedMeshPaths);
            Assert.IsTrue(AssetDatabase.Contains(singleResult.GeneratedMeshes[0]));
            Assert.AreSame(
                singleResult.GeneratedMeshes[0],
                singleResult.GeneratedLODGroup.GetComponent<MeshFilter>().sharedMesh);

            var composite = CreateCompositeMeshObject("CompositeSimple", 2);
            var compositeResult = LODGeneratorCore.GenerateSimplifiedMesh(composite, 0.5f, "_Simp", true, _testAssetRoot);
            if (compositeResult.GeneratedLODGroup != null)
            {
                _objectsToDestroy.Add(compositeResult.GeneratedLODGroup);
            }

            Assert.IsTrue(compositeResult.Success, compositeResult.ErrorMessage);
            CollectionAssert.AreEqual(
                new[]
                {
                    $"{_testAssetRoot}/CompositeSimple/CompositeSimple_Part0__Simp.asset",
                    $"{_testAssetRoot}/CompositeSimple/CompositeSimple_Part1__Simp.asset"
                },
                compositeResult.SavedMeshPaths);

            foreach (var mesh in compositeResult.GeneratedMeshes)
            {
                Assert.IsTrue(AssetDatabase.Contains(mesh));
            }
        }

        [Test]
        public void ProcessBatch_WithSaveMeshesToAssets_SavesAllObjectsAndFlushesCleanly()
        {
            var objects = new[]
            {
                CreateCompositeMeshObject("BatchObj0", 2),
                CreateCompositeMeshObject("BatchObj1", 2)
            };
            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(LODPreset.Balanced);
            settings.lodLevelCount = 3;

            var batchResult = LODGeneratorCore.ProcessBatch(objects, settings, null, true, _testAssetRoot);
            foreach (var res in batchResult.Results)
            {
                if (res.GeneratedLODGroup != null)
                {
                    _objectsToDestroy.Add(res.GeneratedLODGroup);
                }
            }

            Assert.IsTrue(batchResult.AllSucceeded);
            Assert.AreEqual(2, batchResult.SuccessCount);
            Assert.AreEqual(4, batchResult.Results[0].SavedMeshPaths.Length);
            Assert.AreEqual(4, batchResult.Results[1].SavedMeshPaths.Length);
            Assert.AreEqual(0, LODGeneratorCore.AssetEditingDepth);
            Assert.IsFalse(LODGeneratorCore.HasPendingAssetSaves);
        }

        [Test]
        public void SaveLODMeshesToAssets_AndSaveAllMeshesFromResult_PersistUnsavedMeshes()
        {
            var sourceA = CreateStaticMeshObject("RetroProp");
            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(LODPreset.Balanced);
            settings.lodLevelCount = 3;

            var unsavedResult = LODGeneratorCore.GenerateLODGroup(sourceA, settings, false);
            if (unsavedResult.GeneratedLODGroup != null)
            {
                _objectsToDestroy.Add(unsavedResult.GeneratedLODGroup);
            }

            Assert.IsTrue(LODGeneratorCore.HasUnsavedMeshes(unsavedResult.GeneratedLODGroup));

            var savedPaths = LODGeneratorCore.SaveLODMeshesToAssets(unsavedResult.GeneratedLODGroup, _testAssetRoot);
            Assert.AreEqual(3, savedPaths.Length);
            Assert.IsFalse(LODGeneratorCore.HasUnsavedMeshes(unsavedResult.GeneratedLODGroup));

            var sourceB = CreateStaticMeshObject("ResultProp");
            var unsavedResultB = LODGeneratorCore.GenerateLODGroup(sourceB, settings, false);
            if (unsavedResultB.GeneratedLODGroup != null)
            {
                _objectsToDestroy.Add(unsavedResultB.GeneratedLODGroup);
            }

            var resultPaths = LODGeneratorCore.SaveAllMeshesFromResult(unsavedResultB, _testAssetRoot);
            Assert.AreEqual(3, resultPaths.Length);
            foreach (var mesh in unsavedResultB.GeneratedMeshes)
            {
                Assert.IsTrue(AssetDatabase.Contains(mesh));
            }
        }
    }
}
