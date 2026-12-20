using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityMeshSimplifier;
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

        [Test]
        public void SimplificationCacheKey_ComparesMeshQualityAndAllOptionsFields()
        {
            var meshA = CreateGridMesh("GridA", 4, 4);
            var meshB = CreateGridMesh("GridB", 4, 4);

            try
            {
                var baseOptions = new SimplificationOptions
                {
                    EnableSmartLink = true,
                    VertexLinkDistance = 0.001,
                    PreserveBorderEdges = false,
                    PreserveUVSeamEdges = false,
                    PreserveUVFoldoverEdges = false,
                    MaxIterationCount = 100,
                    Agressiveness = 7.0,
                    PreserveSurfaceCurvature = false,
                    ManualUVComponentCount = false,
                    UVComponentCount = 2
                };

                var keyBase = new SimplificationCacheKey(meshA, 0.5f, baseOptions);
                var keySame = new SimplificationCacheKey(meshA, 0.5f, baseOptions);
                Assert.AreEqual(keyBase, keySame);
                Assert.AreEqual(keyBase.GetHashCode(), keySame.GetHashCode());

                // Clamped quality equivalence
                var keyClampedHigh1 = new SimplificationCacheKey(meshA, 1.0f, baseOptions);
                var keyClampedHigh2 = new SimplificationCacheKey(meshA, 1.5f, baseOptions);
                Assert.AreEqual(keyClampedHigh1, keyClampedHigh2);
                Assert.AreEqual(keyClampedHigh1.GetHashCode(), keyClampedHigh2.GetHashCode());

                var keyClampedLow1 = new SimplificationCacheKey(meshA, 0.0f, baseOptions);
                var keyClampedLow2 = new SimplificationCacheKey(meshA, -0.5f, baseOptions);
                Assert.AreEqual(keyClampedLow1, keyClampedLow2);
                Assert.AreEqual(keyClampedLow1.GetHashCode(), keyClampedLow2.GetHashCode());

                // Different mesh or quality or null options
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshB, 0.5f, baseOptions));
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.4f, baseOptions));
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, null));

                var keyNull1 = new SimplificationCacheKey(meshA, 0.5f, null);
                var keyNull2 = new SimplificationCacheKey(meshA, 0.5f, null);
                Assert.AreEqual(keyNull1, keyNull2);
                Assert.AreEqual(keyNull1.GetHashCode(), keyNull2.GetHashCode());

                // Each SimplificationOptions field difference produces a distinct key
                var opt = baseOptions; opt.EnableSmartLink = !opt.EnableSmartLink;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.VertexLinkDistance = 0.05;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.PreserveBorderEdges = !opt.PreserveBorderEdges;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.PreserveUVSeamEdges = !opt.PreserveUVSeamEdges;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.PreserveUVFoldoverEdges = !opt.PreserveUVFoldoverEdges;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.MaxIterationCount = 50;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.Agressiveness = 5.0;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.PreserveSurfaceCurvature = !opt.PreserveSurfaceCurvature;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.ManualUVComponentCount = !opt.ManualUVComponentCount;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));

                opt = baseOptions; opt.UVComponentCount = 4;
                Assert.AreNotEqual(keyBase, new SimplificationCacheKey(meshA, 0.5f, opt));
            }
            finally
            {
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
            }
        }

        [Test]
        public void GenerateLODGroup_CompositeWithSharedMeshes_DeduplicatesSimplificationAndSharesInstances()
        {
            const int uniqueMeshes = 2;
            const int copiesPerMesh = 3;
            const int totalRenderers = uniqueMeshes * copiesPerMesh;
            const int lodLevels = 4;

            var meshA = CreateGridMesh("SharedMeshA", 6, 6);
            var meshB = CreateGridMesh("SharedMeshB", 5, 5);
            var root = new GameObject("CompositeSharedRoot");
            LODGenerationResult result = null;
            var simplifyCallCount = 0;

            void CountSimplify(Mesh mesh, float quality, SimplificationOptions? options) => simplifyCallCount++;

            try
            {
                for (var i = 0; i < copiesPerMesh; i++)
                {
                    AddChildMesh(root.transform, $"PartA_{i}", meshA);
                    AddChildMesh(root.transform, $"PartB_{i}", meshB);
                }

                var settings = new LODGeneratorSettings
                {
                    lodLevelCount = lodLevels,
                    qualityFactors = new[] { 1.0f, 0.7f, 0.45f, 0.25f },
                    includeCulledLevel = false
                };

                LODGeneratorCore.OnSimplifyMeshCalled += CountSimplify;
                result = LODGeneratorCore.GenerateLODGroup(root, settings);

                Assert.IsTrue(result.Success, result.ErrorMessage);
                Assert.AreEqual(uniqueMeshes * (lodLevels - 1), simplifyCallCount,
                    "Composite LOD generation should simplify each unique mesh once per LOD level above LOD0.");
                Assert.AreEqual(totalRenderers * lodLevels, result.GeneratedMeshes.Length,
                    "GeneratedMeshes should maintain full renderer coverage across all LOD levels.");

                var lodGroup = result.GeneratedLODGroup.GetComponent<LODGroup>();
                Assert.IsNotNull(lodGroup);
                var lods = lodGroup.GetLODs();
                Assert.AreEqual(lodLevels, lods.Length);

                for (var level = 1; level < lodLevels; level++)
                {
                    var levelMeshes = lods[level].renderers
                        .Select(r => r.GetComponent<MeshFilter>().sharedMesh)
                        .ToArray();

                    Assert.AreEqual(totalRenderers, levelMeshes.Length);

                    // Even indices used meshA, odd indices used meshB
                    var expectedMeshA = levelMeshes[0];
                    var expectedMeshB = levelMeshes[1];
                    Assert.AreNotSame(expectedMeshA, expectedMeshB);

                    for (var i = 0; i < copiesPerMesh; i++)
                    {
                        Assert.AreSame(expectedMeshA, levelMeshes[i * 2],
                            $"LOD{level} renderers sharing meshA should reference the same simplified Mesh instance.");
                        Assert.AreSame(expectedMeshB, levelMeshes[i * 2 + 1],
                            $"LOD{level} renderers sharing meshB should reference the same simplified Mesh instance.");
                    }

                    var expectedVertexTotal = copiesPerMesh * (expectedMeshA.vertexCount + expectedMeshB.vertexCount);
                    Assert.AreEqual(expectedVertexTotal, result.LODVertexCounts[level]);

                    var expectedTriTotal = copiesPerMesh * (GetMeshTriangleCount(expectedMeshA) + GetMeshTriangleCount(expectedMeshB));
                    Assert.AreEqual(expectedTriTotal, result.LODTriangleCounts[level]);
                }
            }
            finally
            {
                LODGeneratorCore.OnSimplifyMeshCalled -= CountSimplify;
                DestroyGeneratedMeshes(result, meshA, meshB);
                if (result?.GeneratedLODGroup != null)
                    Object.DestroyImmediate(result.GeneratedLODGroup);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
            }
        }

        [Test]
        public void GenerateSimplifiedMesh_CompositeWithSharedMeshes_DeduplicatesSimplificationAndSharesInstances()
        {
            const int uniqueMeshes = 2;
            const int copiesPerMesh = 3;
            const int totalRenderers = uniqueMeshes * copiesPerMesh;

            var meshA = CreateGridMesh("SimplifyMeshA", 6, 6);
            var meshB = CreateGridMesh("SimplifyMeshB", 5, 5);
            var root = new GameObject("CompositeSimplifyRoot");
            LODGenerationResult result = null;
            var simplifyCallCount = 0;

            void CountSimplify(Mesh mesh, float quality, SimplificationOptions? options) => simplifyCallCount++;

            try
            {
                for (var i = 0; i < copiesPerMesh; i++)
                {
                    AddChildMesh(root.transform, $"PartA_{i}", meshA);
                    AddChildMesh(root.transform, $"PartB_{i}", meshB);
                }

                var settings = new LODGeneratorSettings();
                LODGeneratorCore.OnSimplifyMeshCalled += CountSimplify;
                result = LODGeneratorCore.GenerateSimplifiedMesh(root, 0.5f, "_Simplified", false, null, settings);

                Assert.IsTrue(result.Success, result.ErrorMessage);
                Assert.AreEqual(uniqueMeshes, simplifyCallCount,
                    "Composite simplification should simplify each unique mesh exactly once.");
                Assert.AreEqual(totalRenderers, result.GeneratedMeshes.Length);

                var expectedMeshA = result.GeneratedMeshes[0];
                var expectedMeshB = result.GeneratedMeshes[1];
                Assert.AreNotSame(expectedMeshA, expectedMeshB);

                for (var i = 0; i < copiesPerMesh; i++)
                {
                    Assert.AreSame(expectedMeshA, result.GeneratedMeshes[i * 2]);
                    Assert.AreSame(expectedMeshB, result.GeneratedMeshes[i * 2 + 1]);
                }

                var expectedVertexTotal = copiesPerMesh * (expectedMeshA.vertexCount + expectedMeshB.vertexCount);
                Assert.AreEqual(expectedVertexTotal, result.LODVertexCounts[0]);
            }
            finally
            {
                LODGeneratorCore.OnSimplifyMeshCalled -= CountSimplify;
                DestroyGeneratedMeshes(result, meshA, meshB);
                if (result?.GeneratedLODGroup != null)
                    Object.DestroyImmediate(result.GeneratedLODGroup);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
            }
        }

        [Test]
        public void ProcessBatch_WithSharedMeshes_DeduplicatesAcrossObjectsWithoutGlobalLeakage()
        {
            const int uniqueMeshes = 2;
            const int lodLevels = 3;

            var meshA = CreateGridMesh("BatchMeshA", 6, 6);
            var meshB = CreateGridMesh("BatchMeshB", 5, 5);
            var objects = new List<GameObject>();
            BatchProcessingResult firstBatch = null;
            BatchProcessingResult secondBatch = null;
            var simplifyCallCount = 0;

            void CountSimplify(Mesh mesh, float quality, SimplificationOptions? options) => simplifyCallCount++;

            try
            {
                for (var i = 0; i < 4; i++)
                {
                    var go = new GameObject($"Prop_{i}");
                    go.AddComponent<MeshFilter>().sharedMesh = i % 2 == 0 ? meshA : meshB;
                    go.AddComponent<MeshRenderer>();
                    objects.Add(go);
                }

                var settings = new LODGeneratorSettings
                {
                    lodLevelCount = lodLevels,
                    qualityFactors = new[] { 1.0f, 0.6f, 0.3f },
                    includeCulledLevel = false
                };

                LODGeneratorCore.OnSimplifyMeshCalled += CountSimplify;
                firstBatch = LODGeneratorCore.ProcessBatch(objects.ToArray(), settings);

                Assert.IsTrue(firstBatch.AllSucceeded);
                Assert.AreEqual(uniqueMeshes * (lodLevels - 1), simplifyCallCount,
                    "Batch processing should simplify each unique mesh once per LOD level across all batch objects.");

                // Matching objects in the same batch share simplified mesh instances
                Assert.AreSame(firstBatch.Results[0].GeneratedMeshes[1], firstBatch.Results[2].GeneratedMeshes[1]);
                Assert.AreSame(firstBatch.Results[0].GeneratedMeshes[2], firstBatch.Results[2].GeneratedMeshes[2]);
                Assert.AreSame(firstBatch.Results[1].GeneratedMeshes[1], firstBatch.Results[3].GeneratedMeshes[1]);
                Assert.AreSame(firstBatch.Results[1].GeneratedMeshes[2], firstBatch.Results[3].GeneratedMeshes[2]);

                // A second independent batch must not reuse meshes from the first batch
                simplifyCallCount = 0;
                secondBatch = LODGeneratorCore.ProcessBatch(objects.ToArray(), settings);

                Assert.IsTrue(secondBatch.AllSucceeded);
                Assert.AreEqual(uniqueMeshes * (lodLevels - 1), simplifyCallCount,
                    "Each batch run must use its own scoped cache without static cross-run caching.");
                Assert.AreNotSame(firstBatch.Results[0].GeneratedMeshes[1], secondBatch.Results[0].GeneratedMeshes[1]);
            }
            finally
            {
                LODGeneratorCore.OnSimplifyMeshCalled -= CountSimplify;
                DestroyBatchResults(firstBatch, meshA, meshB);
                DestroyBatchResults(secondBatch, meshA, meshB);
                foreach (var go in objects)
                    Object.DestroyImmediate(go);
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
            }
        }

        [Test]
        public void GenerateLODGroup_AndProcessBatch_WithSaveMeshesToAssets_SavesUniqueAssetsOnce()
        {
            var tempFolder = $"Assets/GeneratedLODs_Test_{Guid.NewGuid():N}";
            var sharedMesh = CreateGridMesh("SavedSharedMesh", 6, 6);
            var prop1 = new GameObject("SavedProp1");
            var prop2 = new GameObject("SavedProp2");
            BatchProcessingResult batchResult = null;
            var simplifyCallCount = 0;

            void CountSimplify(Mesh mesh, float quality, SimplificationOptions? options) => simplifyCallCount++;

            try
            {
                var sourceAssetPath = LODGeneratorCore.SaveMeshAsset(sharedMesh, tempFolder, "SourceSharedMesh");
                Assert.IsFalse(string.IsNullOrEmpty(sourceAssetPath));
                sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(sourceAssetPath) ?? sharedMesh;

                AddChildMesh(prop1.transform, "Part1", sharedMesh);
                AddChildMesh(prop1.transform, "Part2", sharedMesh);
                prop2.AddComponent<MeshFilter>().sharedMesh = sharedMesh;
                prop2.AddComponent<MeshRenderer>();

                var settings = new LODGeneratorSettings
                {
                    lodLevelCount = 3,
                    qualityFactors = new[] { 1.0f, 0.6f, 0.3f },
                    includeCulledLevel = false
                };

                LODGeneratorCore.OnSimplifyMeshCalled += CountSimplify;
                batchResult = LODGeneratorCore.ProcessBatch(
                    new[] { prop1, prop2 },
                    settings,
                    null,
                    true,
                    tempFolder);

                Assert.IsTrue(batchResult.AllSucceeded);
                Assert.AreEqual(2, simplifyCallCount,
                    "1 unique mesh across 2 simplified LOD levels should invoke SimplifyMesh exactly twice.");

                foreach (var res in batchResult.Results)
                {
                    Assert.IsFalse(LODGeneratorCore.HasUnsavedMeshes(res.GeneratedLODGroup),
                        "All generated LOD meshes should be saved as assets.");
                }

                // Saved mesh asset references should be shared between composite children and across batch objects
                var prop1Lod1MeshA = batchResult.Results[0].GeneratedMeshes[2];
                var prop1Lod1MeshB = batchResult.Results[0].GeneratedMeshes[3];
                var prop2Lod1Mesh = batchResult.Results[1].GeneratedMeshes[1];

                Assert.AreSame(prop1Lod1MeshA, prop1Lod1MeshB);
                Assert.AreSame(prop1Lod1MeshA, prop2Lod1Mesh);
                Assert.IsTrue(AssetDatabase.Contains(prop1Lod1MeshA));

                var distinctSavedPaths = batchResult.Results
                    .SelectMany(r => r.SavedMeshPaths ?? Array.Empty<string>())
                    .Where(p => !string.IsNullOrEmpty(p))
                    .Distinct()
                    .ToArray();

                Assert.AreEqual(2, distinctSavedPaths.Length,
                    "Only one .asset file per unique simplified mesh and LOD level should be created.");
            }
            finally
            {
                LODGeneratorCore.OnSimplifyMeshCalled -= CountSimplify;
                if (batchResult?.Results != null)
                {
                    foreach (var res in batchResult.Results)
                    {
                        if (res?.GeneratedLODGroup != null)
                            Object.DestroyImmediate(res.GeneratedLODGroup);
                    }
                }
                Object.DestroyImmediate(prop1);
                Object.DestroyImmediate(prop2);
                if (sharedMesh != null && !AssetDatabase.Contains(sharedMesh))
                    Object.DestroyImmediate(sharedMesh);
                if (AssetDatabase.IsValidFolder(tempFolder))
                    AssetDatabase.DeleteAsset(tempFolder);
            }
        }

        private static Mesh CreateGridMesh(string name, int widthSegments, int heightSegments)
        {
            var mesh = new Mesh { name = name };
            var vertsX = widthSegments + 1;
            var vertsY = heightSegments + 1;
            var vertices = new Vector3[vertsX * vertsY];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[widthSegments * heightSegments * 6];

            for (var y = 0; y < vertsY; y++)
            {
                for (var x = 0; x < vertsX; x++)
                {
                    var idx = y * vertsX + x;
                    vertices[idx] = new Vector3(x, Mathf.Sin(x * 0.5f) * Mathf.Cos(y * 0.5f), y);
                    uvs[idx] = new Vector2((float)x / widthSegments, (float)y / heightSegments);
                }
            }

            var t = 0;
            for (var y = 0; y < heightSegments; y++)
            {
                for (var x = 0; x < widthSegments; x++)
                {
                    var i0 = y * vertsX + x;
                    var i1 = i0 + 1;
                    var i2 = i0 + vertsX;
                    var i3 = i2 + 1;

                    triangles[t++] = i0;
                    triangles[t++] = i2;
                    triangles[t++] = i1;

                    triangles[t++] = i1;
                    triangles[t++] = i2;
                    triangles[t++] = i3;
                }
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            return mesh;
        }

        private static void AddChildMesh(Transform parent, string name, Mesh mesh)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            child.AddComponent<MeshRenderer>();
        }

        private static int GetMeshTriangleCount(Mesh mesh)
        {
            var indexCount = 0;
            for (var i = 0; i < mesh.subMeshCount; i++)
                indexCount += (int)mesh.GetIndexCount(i);
            return indexCount / 3;
        }

        private static void DestroyGeneratedMeshes(LODGenerationResult result, params Mesh[] excludedMeshes)
        {
            if (result?.GeneratedMeshes == null)
                return;

            var destroyed = new HashSet<Mesh>(excludedMeshes);
            foreach (var mesh in result.GeneratedMeshes)
            {
                if (mesh != null && destroyed.Add(mesh) && !AssetDatabase.Contains(mesh))
                    Object.DestroyImmediate(mesh);
            }
        }

        private static void DestroyBatchResults(BatchProcessingResult batchResult, params Mesh[] excludedMeshes)
        {
            if (batchResult?.Results == null)
                return;

            var destroyed = new HashSet<Mesh>(excludedMeshes);
            foreach (var res in batchResult.Results)
            {
                if (res?.GeneratedMeshes != null)
                {
                    foreach (var mesh in res.GeneratedMeshes)
                    {
                        if (mesh != null && destroyed.Add(mesh) && !AssetDatabase.Contains(mesh))
                            Object.DestroyImmediate(mesh);
                    }
                }

                if (res?.GeneratedLODGroup != null)
                    Object.DestroyImmediate(res.GeneratedLODGroup);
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
}
