using NUnit.Framework;
using UnityEditor;
using UnityEngine;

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
        public void GenerateLODGroup_WithVRPreset_ConfiguresCrossFadeAndDeactivatesSourceWithUndo()
        {
            var mesh = CreateSimpleQuadMesh();
            var source = new GameObject("TestVRSingle");
            source.AddComponent<MeshFilter>().sharedMesh = mesh;
            source.AddComponent<MeshRenderer>();

            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(LODPreset.VR);

            LODGenerationResult result = null;
            try
            {
                result = LODGeneratorCore.GenerateLODGroup(source, settings);

                Assert.IsTrue(result.Success, result.ErrorMessage);
                Assert.IsNotNull(result.GeneratedLODGroup);

                var lodGroup = result.GeneratedLODGroup.GetComponent<LODGroup>();
                Assert.IsNotNull(lodGroup);
                Assert.AreEqual(LODFadeMode.CrossFade, lodGroup.fadeMode);
                Assert.IsTrue(lodGroup.animateCrossFading);
                Assert.IsFalse(source.activeSelf, "Source object should be deactivated when deactivateSourceObject is true");

                Undo.PerformUndo();

                Assert.IsTrue(source.activeSelf, "Undo should re-enable the deactivated source object");
                Assert.IsTrue(result.GeneratedLODGroup == null, "Undo should destroy the generated LODGroup in the same Undo step");
            }
            finally
            {
                if (result != null && result.GeneratedLODGroup != null)
                    Object.DestroyImmediate(result.GeneratedLODGroup);
                if (source != null)
                    Object.DestroyImmediate(source);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void GenerateCompositeLODGroup_WithVRPreset_ConfiguresCrossFadeAndDeactivatesSourceWithUndo()
        {
            var meshA = CreateSimpleQuadMesh();
            var meshB = CreateSimpleQuadMesh();
            var root = new GameObject("TestVRComposite");

            var childA = new GameObject("ChildA");
            childA.transform.SetParent(root.transform);
            childA.AddComponent<MeshFilter>().sharedMesh = meshA;
            childA.AddComponent<MeshRenderer>();

            var childB = new GameObject("ChildB");
            childB.transform.SetParent(root.transform);
            childB.AddComponent<MeshFilter>().sharedMesh = meshB;
            childB.AddComponent<MeshRenderer>();

            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(LODPreset.VR);

            LODGenerationResult result = null;
            try
            {
                result = LODGeneratorCore.GenerateLODGroup(root, settings);

                Assert.IsTrue(result.Success, result.ErrorMessage);
                Assert.IsNotNull(result.GeneratedLODGroup);

                var lodGroup = result.GeneratedLODGroup.GetComponent<LODGroup>();
                Assert.IsNotNull(lodGroup);
                Assert.AreEqual(LODFadeMode.CrossFade, lodGroup.fadeMode);
                Assert.IsTrue(lodGroup.animateCrossFading);
                Assert.IsFalse(root.activeSelf, "Composite source object should be deactivated");

                Undo.PerformUndo();

                Assert.IsTrue(root.activeSelf, "Undo should re-enable the composite source object");
                Assert.IsTrue(result.GeneratedLODGroup == null, "Undo should destroy the composite LODGroup in the same Undo step");
            }
            finally
            {
                if (result != null && result.GeneratedLODGroup != null)
                    Object.DestroyImmediate(result.GeneratedLODGroup);
                if (root != null)
                    Object.DestroyImmediate(root);
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
            }
        }

        [Test]
        public void GenerateLODGroup_WhenDeactivateSourceDisabled_KeepsSourceActive()
        {
            var mesh = CreateSimpleQuadMesh();
            var source = new GameObject("TestKeepActive");
            source.AddComponent<MeshFilter>().sharedMesh = mesh;
            source.AddComponent<MeshRenderer>();

            var settings = new LODGeneratorSettings
            {
                deactivateSourceObject = false
            };

            LODGenerationResult result = null;
            try
            {
                result = LODGeneratorCore.GenerateLODGroup(source, settings);

                Assert.IsTrue(result.Success, result.ErrorMessage);
                Assert.IsTrue(source.activeSelf, "Source object should remain active when deactivateSourceObject is false");
            }
            finally
            {
                if (result != null && result.GeneratedLODGroup != null)
                    Object.DestroyImmediate(result.GeneratedLODGroup);
                if (source != null)
                    Object.DestroyImmediate(source);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void BuildPreviewMeshes_AndDestroyPreviewMeshes_HandlesStaticAndComposite()
        {
            var mesh = CreateSimpleQuadMesh();
            var source = new GameObject("TestPreviewSource");
            source.AddComponent<MeshFilter>().sharedMesh = mesh;
            source.AddComponent<MeshRenderer>();

            try
            {
                var lod0Entries = LODGeneratorCore.BuildPreviewMeshes(source, 1.0f);
                Assert.AreEqual(1, lod0Entries.Count);
                Assert.IsFalse(lod0Entries[0].OwnsMesh);
                Assert.AreSame(mesh, lod0Entries[0].Mesh);
                LODGeneratorCore.DestroyPreviewMeshes(lod0Entries);
                Assert.AreEqual(0, lod0Entries.Count);
                Assert.IsTrue(mesh != null, "Original source mesh must not be destroyed");

                var lod1Entries = LODGeneratorCore.BuildPreviewMeshes(source, 0.5f);
                Assert.AreEqual(1, lod1Entries.Count);
                Assert.IsTrue(lod1Entries[0].OwnsMesh);
                var previewMesh = lod1Entries[0].Mesh;
                Assert.IsNotNull(previewMesh);
                LODGeneratorCore.DestroyPreviewMeshes(lod1Entries);
                Assert.AreEqual(0, lod1Entries.Count);
                Assert.IsTrue(previewMesh == null, "Temporary preview mesh should be destroyed");
            }
            finally
            {
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void ProcessBatch_WhenCancelled_StopsEarlyAndSetsWasCancelled()
        {
            var mesh = CreateSimpleQuadMesh();
            var objA = new GameObject("BatchA");
            objA.AddComponent<MeshFilter>().sharedMesh = mesh;
            objA.AddComponent<MeshRenderer>();

            var objB = new GameObject("BatchB");
            objB.AddComponent<MeshFilter>().sharedMesh = mesh;
            objB.AddComponent<MeshRenderer>();

            var objC = new GameObject("BatchC");
            objC.AddComponent<MeshFilter>().sharedMesh = mesh;
            objC.AddComponent<MeshRenderer>();

            var settings = new LODGeneratorSettings { deactivateSourceObject = false };
            BatchProcessingResult batchResult = null;
            var processedChecks = 0;

            try
            {
                batchResult = LODGeneratorCore.ProcessBatch(
                    new[] { objA, objB, objC },
                    settings,
                    shouldCancel: () => processedChecks++ >= 1);

                Assert.IsTrue(batchResult.WasCancelled);
                Assert.IsFalse(batchResult.AllSucceeded);
                Assert.AreEqual(3, batchResult.TotalObjects);
                Assert.AreEqual(1, batchResult.SuccessCount);
                Assert.AreEqual(0, batchResult.FailureCount);
                Assert.AreEqual(1, batchResult.Results.Length);
            }
            finally
            {
                if (batchResult?.Results != null)
                {
                    foreach (var r in batchResult.Results)
                    {
                        if (r?.GeneratedLODGroup != null)
                            Object.DestroyImmediate(r.GeneratedLODGroup);
                    }
                }
                Object.DestroyImmediate(objA);
                Object.DestroyImmediate(objB);
                Object.DestroyImmediate(objC);
                Object.DestroyImmediate(mesh);
            }
        }

        private static Mesh CreateSimpleQuadMesh()
        {
            var mesh = new Mesh { name = "TestQuad" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(1f, 0f, 0f),
                new Vector3(1f, 1f, 0f),
                new Vector3(0f, 1f, 0f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            return mesh;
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

        [Test]
        public void AllSucceeded_WhenCancelledWithNoFailures_ReturnsFalse()
        {
            var result = new BatchProcessingResult
            {
                TotalObjects = 3,
                SuccessCount = 1,
                FailureCount = 0,
                WasCancelled = true
            };

            Assert.IsFalse(result.AllSucceeded);
            Assert.IsTrue(result.WasCancelled);
        }
    }
}
