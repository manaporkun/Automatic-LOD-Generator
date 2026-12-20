using System;
using System.Collections.Generic;
using System.IO;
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

        [Test]
        public void ProcessBatch_WithNullAndDestroyedEntries_AndProgressCallback_CompletesWithoutThrowing()
        {
            var validMesh = CreateValidTestMesh("ValidBatchMesh");
            var validObj = CreateMeshGameObject("ValidBatchObj", validMesh);
            var destroyedObj = new GameObject("DestroyedBatchObj");
            Object.DestroyImmediate(destroyedObj);

            var settings = new LODGeneratorSettings { lodLevelCount = 2 };
            var progressUpdates = new List<string>();
            BatchProcessingResult batchResult = null;

            try
            {
                Assert.DoesNotThrow(() =>
                {
                    batchResult = LODGeneratorCore.ProcessBatch(
                        new[] { null, destroyedObj, validObj },
                        settings,
                        (progress, status) => progressUpdates.Add(status));
                });

                Assert.IsNotNull(batchResult);
                Assert.AreEqual(3, batchResult.TotalObjects);
                Assert.AreEqual(1, batchResult.SuccessCount);
                Assert.AreEqual(2, batchResult.FailureCount);
                Assert.AreEqual(0, batchResult.SkippedCount);
                Assert.IsFalse(batchResult.WasCancelled);
                Assert.IsFalse(batchResult.AllSucceeded);
                Assert.GreaterOrEqual(progressUpdates.Count, 4);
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

                Object.DestroyImmediate(validObj);
                Object.DestroyImmediate(validMesh);
            }
        }

        [Test]
        public void ProcessBatch_WhenCancelledMidBatch_StopsRemainingObjectsAndReportsSkipped()
        {
            var meshA = CreateValidTestMesh("CancelBatchMeshA");
            var meshB = CreateValidTestMesh("CancelBatchMeshB");
            var meshC = CreateValidTestMesh("CancelBatchMeshC");
            var objA = CreateMeshGameObject("CancelBatchObjA", meshA);
            var objB = CreateMeshGameObject("CancelBatchObjB", meshB);
            var objC = CreateMeshGameObject("CancelBatchObjC", meshC);

            var settings = new LODGeneratorSettings { lodLevelCount = 2 };
            var progressCalls = 0;
            BatchProcessingResult batchResult = null;

            try
            {
                batchResult = LODGeneratorCore.ProcessBatch(
                    new[] { objA, objB, objC },
                    settings,
                    (progress, status) => progressCalls++,
                    saveMeshesToAssets: false,
                    meshSavePath: null,
                    isCancelled: () => progressCalls >= 2);

                Assert.IsNotNull(batchResult);
                Assert.IsTrue(batchResult.WasCancelled);
                Assert.IsFalse(batchResult.AllSucceeded);
                Assert.AreEqual(3, batchResult.TotalObjects);
                Assert.AreEqual(1, batchResult.SuccessCount);
                Assert.AreEqual(2, batchResult.SkippedCount);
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
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
                Object.DestroyImmediate(meshC);
            }
        }

        [Test]
        public void LODJobRunner_CancelMidBatch_TransitionsToCancelledAndStopsProcessing()
        {
            var objA = new GameObject("RunnerObjA");
            var objB = new GameObject("RunnerObjB");
            var objC = new GameObject("RunnerObjC");
            var runner = new LODJobRunner();
            BatchProcessingResult completedResult = null;

            try
            {
                Assert.AreEqual(LODJobState.Idle, runner.State);

                var started = runner.StartBatch(
                    new[] { objA, objB, objC },
                    (obj, isCancelled) => new LODGenerationResult
                    {
                        SourceObject = obj,
                        Success = true
                    },
                    onCompleted: result => completedResult = result);

                Assert.IsTrue(started);
                Assert.AreEqual(LODJobState.Running, runner.State);

                // Process first object
                runner.Step();
                Assert.AreEqual(LODJobState.Running, runner.State);

                // Cancel before second object
                runner.Cancel();

                Assert.AreEqual(LODJobState.Cancelled, runner.State);
                Assert.IsFalse(runner.IsRunning);
                Assert.IsNotNull(completedResult);
                Assert.IsTrue(completedResult.WasCancelled);
                Assert.AreEqual(1, completedResult.SuccessCount);
                Assert.AreEqual(0, completedResult.FailureCount);
                Assert.AreEqual(2, completedResult.SkippedCount);
            }
            finally
            {
                runner.Dispose();
                Object.DestroyImmediate(objA);
                Object.DestroyImmediate(objB);
                Object.DestroyImmediate(objC);
            }
        }

        [Test]
        public void LODJobRunner_WithDeletedObjectAndStepException_RecordsFailuresAndCompletes()
        {
            var deletedObj = new GameObject("RunnerDeletedObj");
            var throwingObj = new GameObject("RunnerThrowingObj");
            var validObj = new GameObject("RunnerValidObj");
            var runner = new LODJobRunner();
            BatchProcessingResult completedResult = null;

            try
            {
                runner.StartBatch(
                    new[] { deletedObj, throwingObj, validObj },
                    (obj, isCancelled) =>
                    {
                        if (obj == throwingObj)
                            throw new InvalidOperationException("Simulated step failure");

                        return new LODGenerationResult
                        {
                            SourceObject = obj,
                            Success = true
                        };
                    },
                    onCompleted: result => completedResult = result);

                // Destroy queued object after batch started
                Object.DestroyImmediate(deletedObj);

                runner.Step();
                runner.Step();
                runner.Step();

                Assert.AreEqual(LODJobState.Completed, runner.State);
                Assert.IsFalse(runner.IsRunning);
                Assert.IsNotNull(completedResult);
                Assert.IsFalse(completedResult.WasCancelled);
                Assert.AreEqual(3, completedResult.TotalObjects);
                Assert.AreEqual(1, completedResult.SuccessCount);
                Assert.AreEqual(2, completedResult.FailureCount);
                Assert.AreEqual(0, completedResult.SkippedCount);
            }
            finally
            {
                runner.Dispose();
                if (deletedObj != null) Object.DestroyImmediate(deletedObj);
                Object.DestroyImmediate(throwingObj);
                Object.DestroyImmediate(validObj);
            }
        }

        [Test]
        public void GenerateLODGroup_WhenCancelledAfterLOD1Save_RollsBackSceneObjectAndAssets()
        {
            var tempRootFolder = $"Assets/TempAutoLODTests_{Guid.NewGuid():N}";
            var mesh = CreateValidTestMesh("RollbackCancelMesh");
            var sourceObj = CreateMeshGameObject("TestRollbackCancelSingle", mesh);
            var settings = new LODGeneratorSettings { lodLevelCount = 3 };
            var cancelCheckCount = 0;
            var hadSavedAssetBeforeCancel = false;

            try
            {
                // Allow initial checks + LOD0 + LOD1 (including SaveMeshAsset), then cancel at LOD2
                var result = LODGeneratorCore.GenerateLODGroup(
                    sourceObj,
                    settings,
                    saveMeshesToAssets: true,
                    meshSavePath: tempRootFolder,
                    isCancelled: () =>
                    {
                        if (++cancelCheckCount >= 7)
                        {
                            hadSavedAssetBeforeCancel = CountAssetFiles(tempRootFolder) > 0;
                            return true;
                        }
                        return false;
                    });

                Assert.IsTrue(hadSavedAssetBeforeCancel, "Expected LOD1 .asset file to exist before cancellation.");
                Assert.IsFalse(result.Success);
                Assert.IsTrue(result.WasCancelled);
                Assert.IsNull(result.GeneratedLODGroup);
                Assert.IsNull(result.SavedMeshPaths);
                Assert.IsNull(GameObject.Find("TestRollbackCancelSingle_LODGroup"));
                AssertNoAssetFilesExist(tempRootFolder);
            }
            finally
            {
                CleanupGeneratedObject("TestRollbackCancelSingle_LODGroup");
                Object.DestroyImmediate(sourceObj);
                Object.DestroyImmediate(mesh);
                CleanupTempFolder(tempRootFolder);
            }
        }

        [Test]
        public void GenerateLODGroup_WhenExceptionOccursAfterLOD1Save_RollsBackSceneObjectAndAssets()
        {
            var tempRootFolder = $"Assets/TempAutoLODTests_{Guid.NewGuid():N}";
            var mesh = CreateValidTestMesh("RollbackExceptionMesh");
            var sourceObj = CreateMeshGameObject("TestRollbackExceptionSingle", mesh);
            var settings = new LODGeneratorSettings { lodLevelCount = 3 };
            var checkCount = 0;
            var hadSavedAssetBeforeException = false;

            try
            {
                var result = LODGeneratorCore.GenerateLODGroup(
                    sourceObj,
                    settings,
                    saveMeshesToAssets: true,
                    meshSavePath: tempRootFolder,
                    isCancelled: () =>
                    {
                        if (++checkCount >= 7)
                        {
                            hadSavedAssetBeforeException = CountAssetFiles(tempRootFolder) > 0;
                            throw new InvalidOperationException("Simulated mid-generation failure");
                        }
                        return false;
                    });

                Assert.IsTrue(hadSavedAssetBeforeException, "Expected LOD1 .asset file to exist before exception.");
                Assert.IsFalse(result.Success);
                Assert.IsFalse(result.WasCancelled);
                Assert.IsNull(result.GeneratedLODGroup);
                Assert.IsNull(result.SavedMeshPaths);
                Assert.IsNull(GameObject.Find("TestRollbackExceptionSingle_LODGroup"));
                AssertNoAssetFilesExist(tempRootFolder);
            }
            finally
            {
                CleanupGeneratedObject("TestRollbackExceptionSingle_LODGroup");
                Object.DestroyImmediate(sourceObj);
                Object.DestroyImmediate(mesh);
                CleanupTempFolder(tempRootFolder);
            }
        }

        [Test]
        public void GenerateCompositeLODGroup_WhenExceptionOccursMidGeneration_RollsBackSceneObjectAndAssets()
        {
            var tempRootFolder = $"Assets/TempAutoLODTests_{Guid.NewGuid():N}";
            var meshA = CreateValidTestMesh("CompRollbackMeshA");
            var meshB = CreateValidTestMesh("CompRollbackMeshB");
            var root = CreateCompositeGameObject("TestCompositeRollback", meshA, meshB);
            var settings = new LODGeneratorSettings { lodLevelCount = 2 };
            var checkCount = 0;
            var hadSavedAssetBeforeException = false;

            try
            {
                // Allow LOD0 (2 children) + LOD1 childA (including SaveMeshAsset), then throw on LOD1 childB
                var result = LODGeneratorCore.GenerateLODGroup(
                    root,
                    settings,
                    saveMeshesToAssets: true,
                    meshSavePath: tempRootFolder,
                    isCancelled: () =>
                    {
                        if (++checkCount >= 12)
                        {
                            hadSavedAssetBeforeException = CountAssetFiles(tempRootFolder) > 0;
                            throw new InvalidOperationException("Simulated composite LOD failure");
                        }
                        return false;
                    });

                Assert.IsTrue(hadSavedAssetBeforeException, "Expected composite LOD1 childA .asset file to exist before exception.");
                Assert.IsFalse(result.Success);
                Assert.IsNull(result.GeneratedLODGroup);
                Assert.IsNull(result.SavedMeshPaths);
                Assert.IsNull(GameObject.Find("TestCompositeRollback_LODGroup"));
                AssertNoAssetFilesExist(tempRootFolder);
            }
            finally
            {
                CleanupGeneratedObject("TestCompositeRollback_LODGroup");
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
                CleanupTempFolder(tempRootFolder);
            }
        }

        [Test]
        public void GenerateCompositeSimplifiedMesh_WhenExceptionOccursMidGeneration_RollsBackSceneObjectAndAssets()
        {
            var tempRootFolder = $"Assets/TempAutoLODTests_{Guid.NewGuid():N}";
            var meshA = CreateValidTestMesh("CompSimplifyMeshA");
            var meshB = CreateValidTestMesh("CompSimplifyMeshB");
            var root = CreateCompositeGameObject("TestCompositeSimplifyRollback", meshA, meshB);
            var checkCount = 0;
            var hadSavedAssetBeforeException = false;

            try
            {
                // Allow initial checks + childA simplification and asset save, then throw on childB
                var result = LODGeneratorCore.GenerateSimplifiedMesh(
                    root,
                    0.5f,
                    "_Simplified",
                    saveMeshToAssets: true,
                    meshSavePath: tempRootFolder,
                    settings: null,
                    isCancelled: () =>
                    {
                        if (++checkCount >= 6)
                        {
                            hadSavedAssetBeforeException = CountAssetFiles(tempRootFolder) > 0;
                            throw new InvalidOperationException("Simulated composite simplify failure");
                        }
                        return false;
                    });

                Assert.IsTrue(hadSavedAssetBeforeException, "Expected composite childA .asset file to exist before exception.");
                Assert.IsFalse(result.Success);
                Assert.IsNull(result.GeneratedLODGroup);
                Assert.IsNull(result.SavedMeshPaths);
                Assert.IsNull(GameObject.Find("TestCompositeSimplifyRollback_Simplified"));
                AssertNoAssetFilesExist(tempRootFolder);
            }
            finally
            {
                CleanupGeneratedObject("TestCompositeSimplifyRollback_Simplified");
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
                CleanupTempFolder(tempRootFolder);
            }
        }

        private static Mesh CreateValidTestMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(1f, 0f, 0f),
                new Vector3(0f, 1f, 0f),
                new Vector3(1f, 1f, 0f)
            };
            mesh.triangles = new[] { 0, 1, 2, 2, 1, 3 };
            mesh.RecalculateNormals();
            return mesh;
        }

        private static GameObject CreateMeshGameObject(string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }

        private static GameObject CreateCompositeGameObject(string name, Mesh meshA, Mesh meshB)
        {
            var root = new GameObject(name);

            var childA = CreateMeshGameObject("ChildA", meshA);
            childA.transform.SetParent(root.transform);

            var childB = CreateMeshGameObject("ChildB", meshB);
            childB.transform.SetParent(root.transform);

            return root;
        }

        private static int CountAssetFiles(string folderPath)
        {
            if (!Directory.Exists(folderPath))
                return 0;

            return Directory.GetFiles(folderPath, "*.asset", SearchOption.AllDirectories).Length;
        }

        private static void AssertNoAssetFilesExist(string folderPath)
        {
            Assert.AreEqual(0, CountAssetFiles(folderPath), $"Expected zero orphaned .asset files in '{folderPath}'.");
        }

        private static void CleanupGeneratedObject(string objectName)
        {
            var generated = GameObject.Find(objectName);
            if (generated != null)
            {
                Object.DestroyImmediate(generated);
            }
        }

        private static void CleanupTempFolder(string folderPath)
        {
            if (Directory.Exists(folderPath))
            {
                AssetDatabase.DeleteAsset(folderPath);
                if (Directory.Exists(folderPath))
                {
                    Directory.Delete(folderPath, true);
                }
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

        [Test]
        public void AllSucceeded_WhenCancelled_ReturnsFalse()
        {
            var result = new BatchProcessingResult
            {
                TotalObjects = 3,
                SuccessCount = 2,
                FailureCount = 0,
                SkippedCount = 1,
                WasCancelled = true
            };

            Assert.IsFalse(result.AllSucceeded);
        }

        [Test]
        public void AllSucceeded_WithSkippedObjects_ReturnsFalse()
        {
            var result = new BatchProcessingResult
            {
                TotalObjects = 3,
                SuccessCount = 2,
                FailureCount = 0,
                SkippedCount = 1,
                WasCancelled = false
            };

            Assert.IsFalse(result.AllSucceeded);
        }
    }
}
