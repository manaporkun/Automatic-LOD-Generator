using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace Plugins.AutoLODGenerator.Editor
{
    /// <summary>
    /// Main editor window for Auto LOD Generator.
    /// Provides a modern, unified interface for LOD generation and mesh simplification.
    /// </summary>
    public class AutoLODWindow : EditorWindow
    {
        #region Constants

        private const string WindowTitle = "Auto LOD Generator";
        private const float MinWindowWidth = 420f;
        private const float MinWindowHeight = 600f;
        private const string IconPath = "Assets/Plugins/Auto-LOD-Generator/Editor/icon.png";
        private const string PackageIconPath = "Packages/com.manaporkun.auto-lod-generator/Editor/icon.png";

        #endregion

        #region Private Fields

        // Tab state
        private int _selectedTab;
        private readonly string[] _tabNames = { "LOD Group", "Simplify Mesh", "Batch Process", "Presets" };

        // Settings
        private LODGeneratorSettings _settings;
        private LODPreset _selectedPreset = LODPreset.Balanced;

        // Object selection
        private List<GameObject> _selectedObjects = new List<GameObject>();
        private Vector2 _objectListScrollPos;

        // Simplify mesh tab
        private float _simplifyQuality = 0.5f;
        private GameObject _singleObject;

        // Batch processing
        private LODJobRunner _jobRunner;
        private bool _isProcessing;
        private float _processingProgress;
        private string _processingStatus = "";
        private BatchProcessingResult _lastBatchResult;
        private bool _isDisabling;

        // Mesh saving options
        private bool _saveMeshesToAssets = true;
        private string _meshSavePath = "Assets/GeneratedLODs";

        // Custom presets
        private string _newPresetName = "";
        private string[] _customPresetNames = new string[0];
        private int _selectedCustomPresetIndex = -1;
        private Vector2 _presetListScrollPos;
        private bool _showPresetFolderSettings;
        private string _presetFolderPath;

        // UI State
        private Vector2 _lodGroupScrollPos;
        private Vector2 _simplifyScrollPos;
        private Vector2 _batchScrollPos;
        private Vector2 _presetsScrollPos;
        private Vector2 _resultsScrollPos;
        private bool _showAdvancedSettings;
        private bool _showSaveOptionsLOD = true;
        private bool _showSaveOptionsSimplify = true;
        private bool _showSaveOptionsBatch = true;
        private LODGenerationResult _lastResult;

        // Cached textures and styles
        private Texture2D _iconTexture;
        private GUIStyle _headerStyle;
        private GUIStyle _boxStyle;
        private GUIStyle _statisticsStyle;
        private bool _stylesInitialized;

        #endregion

        #region Window Lifecycle

        [MenuItem("Tools/Auto LOD Generator", false, 100)]
        public static void ShowWindow()
        {
            var window = GetWindow<AutoLODWindow>(WindowTitle);
            window.minSize = new Vector2(MinWindowWidth, MinWindowHeight);
            window.Show();
        }

        private void OnEnable()
        {
            _isDisabling = false;
            _settings = new LODGeneratorSettings();
            _jobRunner = new LODJobRunner();
            _iconTexture = LoadIconTexture();

            // Subscribe to selection and domain reload events
            Selection.selectionChanged += OnSelectionChanged;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            OnSelectionChanged();

            // Refresh custom presets list
            RefreshCustomPresetsList();
        }

        private void OnDisable()
        {
            _isDisabling = true;
            Selection.selectionChanged -= OnSelectionChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            CancelActiveBatchAndCleanup();
        }

        private void OnBeforeAssemblyReload()
        {
            CancelActiveBatchAndCleanup();
        }

        private void CancelActiveBatchAndCleanup()
        {
            try
            {
                _jobRunner?.Dispose();
            }
            finally
            {
                _isProcessing = false;
                _processingProgress = 0f;
                _processingStatus = "";
                EditorUtility.ClearProgressBar();
            }
        }

        private void PruneDestroyedSelectedObjects()
        {
            _selectedObjects.RemoveAll(obj => obj == null);
            if (_singleObject == null)
            {
                _singleObject = null;
            }
        }

        private void OnSelectionChanged()
        {
            // Auto-populate from hierarchy selection
            var selectedGameObjects = Selection.gameObjects
                .Where(go => LODGeneratorCore.ValidateForLODGeneration(go, out _))
                .ToList();

            if (selectedGameObjects.Count > 0)
            {
                _selectedObjects = selectedGameObjects;
                if (_selectedObjects.Count == 1)
                {
                    _singleObject = _selectedObjects[0];
                }
                Repaint();
            }
        }

        private void RefreshCustomPresetsList()
        {
            _customPresetNames = LODGeneratorSettings.GetCustomPresetNames();
            _presetFolderPath = LODGeneratorSettings.GetCustomPresetsFolder();
        }

        /// <summary>
        /// Loads the icon texture, trying multiple paths for compatibility.
        /// Supports both project installation and UPM package installation.
        /// </summary>
        private Texture2D LoadIconTexture()
        {
            // Try project path first
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (texture != null) return texture;

            // Try UPM package path
            texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PackageIconPath);
            if (texture != null) return texture;

            // Try to find by searching
            var guids = AssetDatabase.FindAssets("t:Texture2D AutoLOD icon", new[] { "Assets", "Packages" });
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("Auto-LOD") || path.Contains("AutoLOD"))
                {
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
            }

            return null;
        }

        #endregion

        #region Main GUI

        private void OnGUI()
        {
            InitializeStyles();

            EditorGUILayout.BeginVertical();

            DrawHeader();
            DrawTabs();

            EditorGUILayout.Space(10);

            switch (_selectedTab)
            {
                case 0:
                    DrawLODGroupTab();
                    break;
                case 1:
                    DrawSimplifyTab();
                    break;
                case 2:
                    DrawBatchTab();
                    break;
                case 3:
                    DrawPresetsTab();
                    break;
            }

            EditorGUILayout.EndVertical();
        }

        private void InitializeStyles()
        {
            if (_stylesInitialized) return;

            _headerStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleCenter
            };

            _boxStyle = new GUIStyle(EditorStyles.helpBox)
            {
                padding = new RectOffset(10, 10, 10, 10)
            };

            _statisticsStyle = new GUIStyle(EditorStyles.label)
            {
                richText = true,
                wordWrap = true
            };

            _stylesInitialized = true;
        }

        #endregion

        #region Header and Tabs

        private void DrawHeader()
        {
            EditorGUILayout.BeginHorizontal(_boxStyle);

            if (_iconTexture != null)
            {
                GUILayout.Label(_iconTexture, GUILayout.Width(48), GUILayout.Height(48));
            }

            EditorGUILayout.BeginVertical();
            GUILayout.Label(WindowTitle, _headerStyle);
            GUILayout.Label("Automatic Level of Detail Generator", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndVertical();

            EditorGUILayout.EndHorizontal();
        }

        private void DrawTabs()
        {
            EditorGUILayout.Space(5);
            _selectedTab = GUILayout.Toolbar(_selectedTab, _tabNames);
        }

        #endregion

        #region LOD Group Tab

        private void DrawLODGroupTab()
        {
            PruneDestroyedSelectedObjects();

            _lodGroupScrollPos = EditorGUILayout.BeginScrollView(_lodGroupScrollPos);
            EditorGUILayout.BeginVertical(_boxStyle);

            // Object Selection Section
            DrawSectionHeader("Object Selection");
            DrawObjectSelection();

            EditorGUILayout.Space(10);

            // Settings Section
            DrawSectionHeader("LOD Settings");
            DrawLODSettings();

            EditorGUILayout.Space(10);

            // Save Options
            DrawSaveOptions(ref _showSaveOptionsLOD);

            EditorGUILayout.Space(10);

            // Preview Section
            if (_selectedObjects.Count > 0)
            {
                DrawSectionHeader("Preview");
                DrawLODPreview();
            }

            EditorGUILayout.Space(10);

            // Generate Button
            DrawGenerateButton();

            // Results Section
            if (_lastResult != null)
            {
                EditorGUILayout.Space(10);
                DrawResultsSection();
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
        }

        private void DrawObjectSelection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            // Drag and drop area
            var dropArea = GUILayoutUtility.GetRect(0, 50, GUILayout.ExpandWidth(true));
            GUI.Box(dropArea, "Drag & Drop GameObjects here\nor select in Hierarchy", EditorStyles.centeredGreyMiniLabel);

            HandleDragAndDrop(dropArea);

            // Single object field
            EditorGUILayout.Space(5);
            var newObject = EditorGUILayout.ObjectField("Target Object",
                _selectedObjects.Count == 1 ? _selectedObjects[0] : null,
                typeof(GameObject), true) as GameObject;

            if (newObject != null && newObject != (_selectedObjects.Count == 1 ? _selectedObjects[0] : null))
            {
                _selectedObjects.Clear();
                _selectedObjects.Add(newObject);
            }

            // Show selected objects count
            if (_selectedObjects.Count > 1)
            {
                EditorGUILayout.HelpBox($"{_selectedObjects.Count} objects selected", MessageType.Info);
            }

            // Validation message and mesh info
            if (_selectedObjects.Count == 1)
            {
                if (!LODGeneratorCore.ValidateForLODGeneration(_selectedObjects[0], out var error))
                {
                    EditorGUILayout.HelpBox(error, MessageType.Warning);
                }
                else
                {
                    var stats = LODGeneratorCore.GetMeshStatistics(_selectedObjects[0]);
                    var rendererTypeStr = stats.type == MeshRendererType.SkinnedMeshRenderer ? " (Skinned)"
                        : stats.type == MeshRendererType.Composite ? " (Composite)"
                        : " (Static)";
                    EditorGUILayout.LabelField($"Mesh{rendererTypeStr}: {stats.vertices:N0} vertices, {stats.triangles:N0} triangles");
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void HandleDragAndDrop(Rect dropArea)
        {
            var evt = Event.current;
            if (!dropArea.Contains(evt.mousePosition)) return;

            switch (evt.type)
            {
                case EventType.DragUpdated:
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    evt.Use();
                    break;

                case EventType.DragPerform:
                    DragAndDrop.AcceptDrag();

                    _selectedObjects.Clear();
                    foreach (var obj in DragAndDrop.objectReferences)
                    {
                        if (obj is GameObject go && LODGeneratorCore.ValidateForLODGeneration(go, out _))
                        {
                            _selectedObjects.Add(go);
                        }
                    }

                    evt.Use();
                    break;
            }
        }

        private void DrawLODSettings()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            // Preset dropdown
            EditorGUI.BeginChangeCheck();
            _selectedPreset = (LODPreset)EditorGUILayout.EnumPopup("Preset", _selectedPreset);
            if (EditorGUI.EndChangeCheck())
            {
                _settings.ApplyPreset(_selectedPreset);
            }

            EditorGUILayout.Space(5);

            // LOD Level Count
            EditorGUI.BeginChangeCheck();
            _settings.lodLevelCount = EditorGUILayout.IntSlider("LOD Levels", _settings.lodLevelCount,
                LODGeneratorSettings.MinLODLevels, LODGeneratorSettings.MaxLODLevels);
            if (EditorGUI.EndChangeCheck())
            {
                _selectedPreset = LODPreset.Custom;
            }

            // Culled level toggle
            EditorGUI.BeginChangeCheck();
            _settings.includeCulledLevel = EditorGUILayout.Toggle("Include Culled Level", _settings.includeCulledLevel);
            if (EditorGUI.EndChangeCheck())
            {
                _selectedPreset = LODPreset.Custom;
            }

            // Advanced settings foldout
            _showAdvancedSettings = EditorGUILayout.Foldout(_showAdvancedSettings, "Advanced Settings", true);

            if (_showAdvancedSettings)
            {
                EditorGUI.indentLevel++;
                DrawAdvancedSettings();
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawAdvancedSettings()
        {
            EditorGUILayout.LabelField("Quality Factors", EditorStyles.boldLabel);
            for (var i = 1; i < _settings.lodLevelCount; i++)
            {
                EditorGUI.BeginChangeCheck();
                _settings.qualityFactors[i] = EditorGUILayout.Slider($"LOD{i} Quality",
                    _settings.qualityFactors[i], 0.01f, 1f);
                if (EditorGUI.EndChangeCheck())
                {
                    _selectedPreset = LODPreset.Custom;
                }
            }

            EditorGUILayout.Space(5);

            EditorGUILayout.LabelField("Screen Transition Heights", EditorStyles.boldLabel);
            for (var i = 0; i < _settings.lodLevelCount; i++)
            {
                EditorGUI.BeginChangeCheck();
                _settings.screenTransitionHeights[i] = EditorGUILayout.Slider($"LOD{i} Transition",
                    _settings.screenTransitionHeights[i], 0.001f, 1f);
                if (EditorGUI.EndChangeCheck())
                {
                    _selectedPreset = LODPreset.Custom;
                }
            }

            if (_settings.includeCulledLevel)
            {
                EditorGUI.BeginChangeCheck();
                _settings.culledTransitionHeight = EditorGUILayout.Slider("Culled Transition",
                    _settings.culledTransitionHeight, 0.001f, 0.1f);
                if (EditorGUI.EndChangeCheck())
                {
                    _selectedPreset = LODPreset.Custom;
                }
            }

            EditorGUILayout.Space(10);
            DrawSimplificationOptions();
        }

        private void DrawSimplificationOptions()
        {
            EditorGUILayout.LabelField("Mesh Simplification Options", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _settings.enableSmartLink = EditorGUILayout.Toggle(
                new GUIContent("Enable Smart Link", "Prevents holes in simplified meshes by linking close vertices"),
                _settings.enableSmartLink);
            if (EditorGUI.EndChangeCheck()) _selectedPreset = LODPreset.Custom;

            if (_settings.enableSmartLink)
            {
                EditorGUI.indentLevel++;
                EditorGUI.BeginChangeCheck();
                var vertexLinkDistanceFloat = (float)_settings.vertexLinkDistance;
                vertexLinkDistanceFloat = EditorGUILayout.Slider(
                    new GUIContent("Vertex Link Distance", "Max distance for vertex linking (increase for large meshes)"),
                    vertexLinkDistanceFloat, 0f, 0.001f);
                _settings.vertexLinkDistance = vertexLinkDistanceFloat;
                if (EditorGUI.EndChangeCheck()) _selectedPreset = LODPreset.Custom;
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(5);

            EditorGUI.BeginChangeCheck();
            _settings.preserveBorders = EditorGUILayout.Toggle(
                new GUIContent("Preserve Borders", "Preserves mesh edge boundaries (good for architectural meshes)"),
                _settings.preserveBorders);
            if (EditorGUI.EndChangeCheck()) _selectedPreset = LODPreset.Custom;

            EditorGUI.BeginChangeCheck();
            _settings.preserveSeams = EditorGUILayout.Toggle(
                new GUIContent("Preserve UV Seams", "Prevents UV stretching at texture seams"),
                _settings.preserveSeams);
            if (EditorGUI.EndChangeCheck()) _selectedPreset = LODPreset.Custom;

            EditorGUI.BeginChangeCheck();
            _settings.preserveFoldovers = EditorGUILayout.Toggle(
                new GUIContent("Preserve UV Foldovers", "Prevents distortion on overlapping UVs"),
                _settings.preserveFoldovers);
            if (EditorGUI.EndChangeCheck()) _selectedPreset = LODPreset.Custom;

            EditorGUILayout.Space(5);
            EditorGUILayout.HelpBox(
                "Tip: Enable 'Preserve Borders' and 'Preserve UV Seams' for best visual quality. " +
                "Disable them for maximum polygon reduction.",
                MessageType.Info);
        }

        private void DrawSaveOptions(ref bool showSaveOptions)
        {
            showSaveOptions = EditorGUILayout.Foldout(showSaveOptions, "Save Options", true);

            if (showSaveOptions)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);

                _saveMeshesToAssets = EditorGUILayout.Toggle("Save Meshes to Assets", _saveMeshesToAssets);

                if (_saveMeshesToAssets)
                {
                    EditorGUILayout.BeginHorizontal();
                    _meshSavePath = EditorGUILayout.TextField("Save Path", _meshSavePath);
                    if (GUILayout.Button("...", GUILayout.Width(30)))
                    {
                        var selectedPath = EditorUtility.OpenFolderPanel("Select Save Folder", "Assets", "");
                        if (!string.IsNullOrEmpty(selectedPath))
                        {
                            // Convert to relative path
                            if (selectedPath.StartsWith(Application.dataPath))
                            {
                                _meshSavePath = "Assets" + selectedPath.Substring(Application.dataPath.Length);
                            }
                        }
                    }
                    EditorGUILayout.EndHorizontal();

                    EditorGUILayout.HelpBox("Meshes will be saved as .asset files for reuse and prefab support.", MessageType.Info);
                }
                else
                {
                    EditorGUILayout.HelpBox(
                        "Meshes will NOT be saved as assets. Simplified LOD levels (LOD1 and beyond) " +
                        "exist only in memory and will be lost if you convert this object to a Prefab. " +
                        "Enable 'Save Meshes to Assets' to prevent this.",
                        MessageType.Warning);
                }

                EditorGUILayout.EndVertical();
            }
        }

        private void DrawLODPreview()
        {
            if (_selectedObjects.Count == 0) return;

            var targetObject = _selectedObjects[0];
            var stats = LODGeneratorCore.GetMeshStatistics(targetObject);
            if (stats.vertices < 0) return;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.LabelField("Estimated LOD Statistics:", EditorStyles.boldLabel);

            for (var i = 0; i < _settings.lodLevelCount; i++)
            {
                var quality = _settings.GetQualityFactor(i);
                var estimatedVerts = LODGeneratorCore.EstimateVertexCount(stats.vertices, quality);
                var estimatedTris = LODGeneratorCore.EstimateVertexCount(stats.triangles, quality);
                var reduction = (1f - quality) * 100f;

                var label = i == 0
                    ? $"LOD{i}: {estimatedVerts:N0} verts, {estimatedTris:N0} tris (Original)"
                    : $"LOD{i}: ~{estimatedVerts:N0} verts, ~{estimatedTris:N0} tris ({reduction:F0}% reduction)";

                EditorGUILayout.LabelField(label, _statisticsStyle);
            }

            if (_settings.includeCulledLevel)
            {
                EditorGUILayout.LabelField($"LOD{_settings.lodLevelCount}: Culled (100% reduction)", _statisticsStyle);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawGenerateButton()
        {
            GUI.enabled = _selectedObjects.Count > 0 && !_isProcessing;

            if (GUILayout.Button("Generate LOD Group", GUILayout.Height(30)))
            {
                GenerateLODForSelectedObjects();
            }

            GUI.enabled = true;
        }

        private void GenerateLODForSelectedObjects()
        {
            PruneDestroyedSelectedObjects();
            if (_selectedObjects.Count == 0) return;

            if (_selectedObjects.Count == 1)
            {
                var targetObject = _selectedObjects[0];
                var targetName = LODJobRunner.GetSafeObjectName(targetObject);
                var settingsSnapshot = _settings.Clone();

                var batchResult = LODJobRunner.RunBatchSynchronously(
                    new[] { targetObject },
                    "Auto LOD Generator - Generating LOD Group",
                    (obj, isCancelled) => LODGeneratorCore.GenerateLODGroup(
                        obj,
                        settingsSnapshot,
                        _saveMeshesToAssets,
                        _meshSavePath,
                        isCancelled),
                    showProgressBar: true);

                if (batchResult.WasCancelled)
                {
                    _lastResult = new LODGenerationResult
                    {
                        SourceObject = targetObject,
                        Success = false,
                        WasCancelled = true,
                        ErrorMessage = "Operation cancelled by user."
                    };
                    Debug.Log($"[Auto LOD] LOD group generation cancelled for '{targetName}'.");
                }
                else if (batchResult.Results != null && batchResult.Results.Length > 0)
                {
                    _lastResult = batchResult.Results[0];

                    if (_lastResult.Success)
                    {
                        Selection.activeGameObject = _lastResult.GeneratedLODGroup;
                        Debug.Log($"[Auto LOD] Successfully generated LOD group for '{targetName}'");
                    }
                    else
                    {
                        Debug.LogError($"[Auto LOD] Failed: {_lastResult.ErrorMessage}");
                    }
                }
            }
            else
            {
                // Switch to batch tab for multiple objects
                _selectedTab = 2;
            }

            Repaint();
        }

        private void DrawResultsSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawSectionHeader("Last Result");

            if (_lastResult.Success)
            {
                EditorGUILayout.HelpBox("LOD Group generated successfully!", MessageType.Info);

                EditorGUILayout.LabelField("Statistics:", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"Original: {_lastResult.OriginalVertexCount:N0} vertices, {_lastResult.OriginalTriangleCount:N0} triangles");

                for (var i = 0; i < _lastResult.LODVertexCounts.Length; i++)
                {
                    var reduction = (1f - ((float)_lastResult.LODVertexCounts[i] / _lastResult.OriginalVertexCount)) * 100f;
                    EditorGUILayout.LabelField($"LOD{i}: {_lastResult.LODVertexCounts[i]:N0} verts ({reduction:F1}% reduction)");
                }

                // Show saved paths if any
                if (_lastResult.SavedMeshPaths != null && _lastResult.SavedMeshPaths.Any(p => !string.IsNullOrEmpty(p)))
                {
                    EditorGUILayout.Space(5);
                    EditorGUILayout.LabelField("Saved Meshes:", EditorStyles.boldLabel);
                    foreach (var path in _lastResult.SavedMeshPaths.Where(p => !string.IsNullOrEmpty(p)))
                    {
                        EditorGUILayout.LabelField($"  {path}", EditorStyles.miniLabel);
                    }
                }
                else if (_lastResult.GeneratedLODGroup != null && 
                         LODGeneratorCore.HasUnsavedMeshes(_lastResult.GeneratedLODGroup))
                {
                    // Show warning if meshes are not saved as assets
                    EditorGUILayout.Space(5);
                    EditorGUILayout.HelpBox(
                        "⚠️ This LOD Group has unsaved meshes. If you convert it to a Prefab, the LODs will disappear. " +
                        "Right-click the object and select 'Auto LOD > Save LOD Meshes to Assets' to fix this.",
                        MessageType.Warning);
                }

                if (GUILayout.Button("Select Generated LOD Group"))
                {
                    Selection.activeGameObject = _lastResult.GeneratedLODGroup;
                }
            }
            else if (_lastResult.WasCancelled)
            {
                EditorGUILayout.HelpBox("LOD generation was cancelled.", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox(_lastResult.ErrorMessage, MessageType.Error);
            }

            EditorGUILayout.EndVertical();
        }

        #endregion

        #region Simplify Tab

        private void DrawSimplifyTab()
        {
            _simplifyScrollPos = EditorGUILayout.BeginScrollView(_simplifyScrollPos);
            EditorGUILayout.BeginVertical(_boxStyle);

            DrawSectionHeader("Single Mesh Simplification");

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            // Object field
            _singleObject = EditorGUILayout.ObjectField("Source Object", _singleObject, typeof(GameObject), true) as GameObject;

            string validationError = null;
            var isValid = _singleObject != null && LODGeneratorCore.ValidateForLODGeneration(_singleObject, out validationError);

            // Validation and mesh info
            if (_singleObject != null)
            {
                if (!isValid)
                {
                    EditorGUILayout.HelpBox(validationError, MessageType.Warning);
                }
                else
                {
                    var stats = LODGeneratorCore.GetMeshStatistics(_singleObject);
                    var rendererTypeStr = stats.type == MeshRendererType.SkinnedMeshRenderer ? " (Skinned)"
                        : stats.type == MeshRendererType.Composite ? " (Composite)"
                        : " (Static)";
                    EditorGUILayout.LabelField($"Original{rendererTypeStr}: {stats.vertices:N0} vertices, {stats.triangles:N0} triangles");
                }
            }

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // Quality slider
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawSectionHeader("Quality Settings");

            _simplifyQuality = EditorGUILayout.Slider("Quality Factor", _simplifyQuality, 0.01f, 0.99f);

            // Quality presets
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("25%")) _simplifyQuality = 0.25f;
            if (GUILayout.Button("50%")) _simplifyQuality = 0.50f;
            if (GUILayout.Button("75%")) _simplifyQuality = 0.75f;
            EditorGUILayout.EndHorizontal();

            // Preview
            if (isValid)
            {
                var stats = LODGeneratorCore.GetMeshStatistics(_singleObject);
                var estimatedVerts = LODGeneratorCore.EstimateVertexCount(stats.vertices, _simplifyQuality);
                var estimatedTris = LODGeneratorCore.EstimateVertexCount(stats.triangles, _simplifyQuality);
                var reduction = (1f - _simplifyQuality) * 100f;

                EditorGUILayout.Space(5);
                EditorGUILayout.LabelField($"Estimated result: ~{estimatedVerts:N0} verts, ~{estimatedTris:N0} tris ({reduction:F0}% reduction)");
            }

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // Simplification options
            _showAdvancedSettings = EditorGUILayout.Foldout(_showAdvancedSettings, "Simplification Options", true);
            if (_showAdvancedSettings)
            {
                EditorGUI.indentLevel++;
                DrawSimplificationOptions();
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(10);

            // Save options
            DrawSaveOptions(ref _showSaveOptionsSimplify);

            EditorGUILayout.Space(10);

            // Simplify button
            GUI.enabled = isValid && !_isProcessing;

            if (GUILayout.Button("Simplify Mesh", GUILayout.Height(30)))
            {
                var targetObject = _singleObject;
                var targetName = LODJobRunner.GetSafeObjectName(targetObject);
                var settingsSnapshot = _settings.Clone();

                var batchResult = LODJobRunner.RunBatchSynchronously(
                    new[] { targetObject },
                    "Auto LOD Generator - Simplifying Mesh",
                    (obj, isCancelled) => LODGeneratorCore.GenerateSimplifiedMesh(
                        obj,
                        _simplifyQuality,
                        "_Simplified",
                        _saveMeshesToAssets,
                        _meshSavePath,
                        settingsSnapshot,
                        isCancelled),
                    showProgressBar: true);

                if (batchResult.WasCancelled)
                {
                    _lastResult = new LODGenerationResult
                    {
                        SourceObject = targetObject,
                        Success = false,
                        WasCancelled = true,
                        ErrorMessage = "Operation cancelled by user."
                    };
                    Debug.Log($"[Auto LOD] Mesh simplification cancelled for '{targetName}'.");
                }
                else if (batchResult.Results != null && batchResult.Results.Length > 0)
                {
                    var result = batchResult.Results[0];
                    _lastResult = result;

                    if (result.Success)
                    {
                        Selection.activeGameObject = result.GeneratedLODGroup;
                        Debug.Log($"[Auto LOD] Successfully simplified '{targetName}'");
                    }
                    else
                    {
                        Debug.LogError($"[Auto LOD] Failed: {result.ErrorMessage}");
                    }
                }

                Repaint();
            }

            GUI.enabled = true;

            // Results
            if (_lastResult != null && _selectedTab == 1)
            {
                EditorGUILayout.Space(10);
                DrawSimplifyResults();
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
        }

        private void DrawSimplifyResults()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawSectionHeader("Result");

            if (_lastResult.Success)
            {
                EditorGUILayout.HelpBox("Mesh simplified successfully!", MessageType.Info);
                EditorGUILayout.LabelField($"Original: {_lastResult.OriginalVertexCount:N0} vertices");
                EditorGUILayout.LabelField($"Simplified: {_lastResult.LODVertexCounts[0]:N0} vertices");

                var actualReduction = (1f - ((float)_lastResult.LODVertexCounts[0] / _lastResult.OriginalVertexCount)) * 100f;
                EditorGUILayout.LabelField($"Actual reduction: {actualReduction:F1}%");

                // Show saved path if any
                if (_lastResult.SavedMeshPaths != null && _lastResult.SavedMeshPaths.Length > 0 && !string.IsNullOrEmpty(_lastResult.SavedMeshPaths[0]))
                {
                    EditorGUILayout.Space(5);
                    EditorGUILayout.LabelField($"Saved to: {_lastResult.SavedMeshPaths[0]}", EditorStyles.miniLabel);
                }
            }
            else if (_lastResult.WasCancelled)
            {
                EditorGUILayout.HelpBox("Mesh simplification was cancelled.", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox(_lastResult.ErrorMessage, MessageType.Error);
            }

            EditorGUILayout.EndVertical();
        }

        #endregion

        #region Batch Tab

        private void DrawBatchTab()
        {
            PruneDestroyedSelectedObjects();

            _batchScrollPos = EditorGUILayout.BeginScrollView(_batchScrollPos);
            EditorGUILayout.BeginVertical(_boxStyle);

            DrawSectionHeader("Batch Processing");

            // Object list
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.LabelField($"Selected Objects: {_selectedObjects.Count}", EditorStyles.boldLabel);

            // Drag and drop area
            var dropArea = GUILayoutUtility.GetRect(0, 40, GUILayout.ExpandWidth(true));
            GUI.Box(dropArea, "Drag & Drop multiple GameObjects here", EditorStyles.centeredGreyMiniLabel);
            HandleDragAndDrop(dropArea);

            // Object list scroll view
            if (_selectedObjects.Count > 0)
            {
                _objectListScrollPos = EditorGUILayout.BeginScrollView(_objectListScrollPos, GUILayout.MaxHeight(150));

                for (var i = _selectedObjects.Count - 1; i >= 0; i--)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.ObjectField(_selectedObjects[i], typeof(GameObject), true);

                    // Show mesh type
                    var type = LODGeneratorCore.GetMeshRendererType(_selectedObjects[i]);
                    var typeLabel = type == MeshRendererType.SkinnedMeshRenderer ? "S"
                        : type == MeshRendererType.Composite ? "C"
                        : "M";
                    GUILayout.Label(typeLabel, GUILayout.Width(20));

                    if (GUILayout.Button("X", GUILayout.Width(25)))
                    {
                        _selectedObjects.RemoveAt(i);
                    }
                    EditorGUILayout.EndHorizontal();
                }

                EditorGUILayout.EndScrollView();

                EditorGUILayout.LabelField("S = Skinned, M = Static Mesh, C = Composite", EditorStyles.miniLabel);
            }

            // Selection helpers
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Add from Selection"))
            {
                foreach (var go in Selection.gameObjects)
                {
                    if (LODGeneratorCore.ValidateForLODGeneration(go, out _) && !_selectedObjects.Contains(go))
                    {
                        _selectedObjects.Add(go);
                    }
                }
            }
            if (GUILayout.Button("Clear All"))
            {
                _selectedObjects.Clear();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // Settings (reuse LOD settings)
            DrawSectionHeader("LOD Settings");
            DrawLODSettings();

            EditorGUILayout.Space(10);

            // Save options
            DrawSaveOptions(ref _showSaveOptionsBatch);

            EditorGUILayout.Space(10);

            // Progress bar and cancel button
            if (_isProcessing)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUI.ProgressBar(
                    EditorGUILayout.GetControlRect(GUILayout.Height(20), GUILayout.ExpandWidth(true)),
                    _processingProgress,
                    _processingStatus);

                var isCancelling = _jobRunner != null && _jobRunner.State == LODJobState.Cancelling;
                GUI.enabled = _jobRunner != null && _jobRunner.State == LODJobState.Running;
                if (GUILayout.Button(isCancelling ? "Cancelling..." : "Cancel", GUILayout.Width(80), GUILayout.Height(20)))
                {
                    _jobRunner.Cancel();
                }
                GUI.enabled = true;
                EditorGUILayout.EndHorizontal();
            }

            // Process button
            GUI.enabled = _selectedObjects.Count > 0 && !_isProcessing;

            if (GUILayout.Button($"Process {_selectedObjects.Count} Objects", GUILayout.Height(30)))
            {
                ProcessBatch();
            }

            GUI.enabled = true;

            // Batch results
            if (_lastBatchResult != null)
            {
                EditorGUILayout.Space(10);
                DrawBatchResults();
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
        }

        private void ProcessBatch()
        {
            if (_jobRunner == null)
            {
                _jobRunner = new LODJobRunner();
            }

            if (_jobRunner.IsRunning)
            {
                return;
            }

            _isProcessing = true;
            _processingProgress = 0f;
            _processingStatus = "Starting...";

            var objects = _selectedObjects.ToArray();
            var settings = _settings.Clone();
            var saveMeshesToAssets = _saveMeshesToAssets;
            var meshSavePath = _meshSavePath;

            var started = _jobRunner.StartBatch(
                objects,
                (obj, isCancelled) => LODGeneratorCore.GenerateLODGroup(
                    obj,
                    settings,
                    saveMeshesToAssets,
                    meshSavePath,
                    isCancelled),
                (progress, status) =>
                {
                    _processingProgress = progress;
                    _processingStatus = status;
                    if (!_isDisabling)
                    {
                        Repaint();
                    }
                },
                batchResult =>
                {
                    _lastBatchResult = batchResult;
                    _isProcessing = false;
                    _processingProgress = batchResult.WasCancelled ? _processingProgress : 1f;
                    _processingStatus = batchResult.WasCancelled ? "Cancelled" : "Complete!";

                    if (batchResult.WasCancelled)
                    {
                        Debug.LogWarning(
                            $"[Auto LOD] Batch processing cancelled: {batchResult.SuccessCount} succeeded, " +
                            $"{batchResult.FailureCount} failed, {batchResult.SkippedCount} skipped " +
                            $"in {batchResult.ProcessingTimeSeconds:F2}s");
                    }
                    else if (batchResult.AllSucceeded)
                    {
                        Debug.Log(
                            $"[Auto LOD] Batch processing complete: {batchResult.SuccessCount} objects processed " +
                            $"in {batchResult.ProcessingTimeSeconds:F2}s");
                    }
                    else
                    {
                        Debug.LogWarning(
                            $"[Auto LOD] Batch processing complete with errors: {batchResult.SuccessCount} succeeded, " +
                            $"{batchResult.FailureCount} failed");
                    }

                    if (!_isDisabling)
                    {
                        Repaint();
                    }
                });

            if (!started)
            {
                _isProcessing = false;
            }
        }

        private void DrawBatchResults()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawSectionHeader("Batch Results");

            if (_lastBatchResult.WasCancelled)
            {
                var processedCount = _lastBatchResult.SuccessCount + _lastBatchResult.FailureCount;
                EditorGUILayout.HelpBox(
                    $"Batch processing cancelled ({processedCount}/{_lastBatchResult.TotalObjects} processed in {_lastBatchResult.ProcessingTimeSeconds:F2}s)\n" +
                    $"Success: {_lastBatchResult.SuccessCount} | Failed: {_lastBatchResult.FailureCount} | Skipped: {_lastBatchResult.SkippedCount}",
                    MessageType.Warning);
            }
            else
            {
                var msgType = _lastBatchResult.AllSucceeded ? MessageType.Info : MessageType.Warning;
                EditorGUILayout.HelpBox(
                    $"Processed {_lastBatchResult.TotalObjects} objects in {_lastBatchResult.ProcessingTimeSeconds:F2}s\n" +
                    $"Success: {_lastBatchResult.SuccessCount} | Failed: {_lastBatchResult.FailureCount}",
                    msgType);
            }

            // Show failures
            var failures = _lastBatchResult.Results != null
                ? _lastBatchResult.Results.Where(r => !r.Success).ToList()
                : new List<LODGenerationResult>();

            if (failures.Count > 0)
            {
                EditorGUILayout.LabelField("Failures:", EditorStyles.boldLabel);
                _resultsScrollPos = EditorGUILayout.BeginScrollView(_resultsScrollPos, GUILayout.MaxHeight(100));

                foreach (var failure in failures)
                {
                    var objectName = LODJobRunner.GetSafeObjectName(failure.SourceObject);
                    EditorGUILayout.LabelField($"- {objectName}: {failure.ErrorMessage}");
                }

                EditorGUILayout.EndScrollView();
            }

            EditorGUILayout.EndVertical();
        }

        #endregion

        #region Presets Tab

        private void DrawPresetsTab()
        {
            _presetsScrollPos = EditorGUILayout.BeginScrollView(_presetsScrollPos);
            EditorGUILayout.BeginVertical(_boxStyle);

            // Current Settings Section
            DrawSectionHeader("Current Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.LabelField($"Preset: {_settings.presetName}");
            EditorGUILayout.LabelField($"LOD Levels: {_settings.lodLevelCount}");
            EditorGUILayout.LabelField($"Include Culled: {_settings.includeCulledLevel}");

            EditorGUILayout.Space(5);

            // Quality factors summary
            var qualityStr = "Quality: ";
            for (var i = 0; i < _settings.lodLevelCount; i++)
            {
                qualityStr += $"LOD{i}={_settings.GetQualityFactor(i):P0} ";
            }
            EditorGUILayout.LabelField(qualityStr, EditorStyles.miniLabel);

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // Save New Preset Section
            DrawSectionHeader("Save Current as Preset");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.BeginHorizontal();
            _newPresetName = EditorGUILayout.TextField("Preset Name", _newPresetName);

            GUI.enabled = !string.IsNullOrWhiteSpace(_newPresetName);
            if (GUILayout.Button("Save", GUILayout.Width(60)))
            {
                if (_settings.SaveAsPreset(_newPresetName))
                {
                    RefreshCustomPresetsList();
                    _newPresetName = "";
                }
            }
            GUI.enabled = true;

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // Preset Folder Settings
            DrawSectionHeader("Preset Storage Location");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            _showPresetFolderSettings = EditorGUILayout.Foldout(_showPresetFolderSettings, "Storage Settings", true);
            if (_showPresetFolderSettings)
            {
                EditorGUILayout.LabelField("Current Folder:", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(_presetFolderPath, EditorStyles.miniLabel);

                EditorGUILayout.Space(5);

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Browse..."))
                {
                    var selectedPath = EditorUtility.OpenFolderPanel("Select Presets Folder", "Assets", "");
                    if (!string.IsNullOrEmpty(selectedPath))
                    {
                        // Convert to relative path
                        if (selectedPath.StartsWith(Application.dataPath))
                        {
                            var relativePath = "Assets" + selectedPath.Substring(Application.dataPath.Length);
                            LODGeneratorSettings.SetCustomPresetsFolder(relativePath);
                            _presetFolderPath = relativePath;
                        }
                        else
                        {
                            EditorUtility.DisplayDialog("Invalid Path",
                                "Please select a folder within the Assets directory.", "OK");
                        }
                    }
                }

                if (GUILayout.Button("Reset to Default"))
                {
                    LODGeneratorSettings.SetCustomPresetsFolder(null);
                    _presetFolderPath = LODGeneratorSettings.GetCustomPresetsFolder();
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.HelpBox(
                    "Presets are now saved in your project folder by default (Assets/Editor/AutoLODGenerator/Presets). " +
                    "This ensures they persist across package updates. Legacy presets from the old location are automatically migrated.",
                    MessageType.Info);
            }

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // Load Custom Preset Section
            DrawSectionHeader("Custom Presets");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            if (_customPresetNames.Length == 0)
            {
                EditorGUILayout.HelpBox("No custom presets saved yet.", MessageType.Info);
            }
            else
            {
                _presetListScrollPos = EditorGUILayout.BeginScrollView(_presetListScrollPos, GUILayout.MaxHeight(150));

                for (var i = 0; i < _customPresetNames.Length; i++)
                {
                    EditorGUILayout.BeginHorizontal();

                    var isSelected = _selectedCustomPresetIndex == i;
                    if (GUILayout.Toggle(isSelected, _customPresetNames[i], "Button"))
                    {
                        _selectedCustomPresetIndex = i;
                    }

                    if (GUILayout.Button("Load", GUILayout.Width(50)))
                    {
                        if (_settings.LoadPreset(_customPresetNames[i]))
                        {
                            _selectedPreset = LODPreset.Custom;
                        }
                    }

                    if (GUILayout.Button("X", GUILayout.Width(25)))
                    {
                        if (EditorUtility.DisplayDialog("Delete Preset",
                            $"Are you sure you want to delete the preset '{_customPresetNames[i]}'?",
                            "Delete", "Cancel"))
                        {
                            LODGeneratorSettings.DeletePreset(_customPresetNames[i]);
                            RefreshCustomPresetsList();
                            _selectedCustomPresetIndex = -1;
                        }
                    }

                    EditorGUILayout.EndHorizontal();
                }

                EditorGUILayout.EndScrollView();
            }

            EditorGUILayout.Space(5);

            if (GUILayout.Button("Refresh List"))
            {
                RefreshCustomPresetsList();
            }

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // Built-in Presets Quick Access
            DrawSectionHeader("Built-in Presets");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Performance"))
            {
                _settings.ApplyPreset(LODPreset.Performance);
                _selectedPreset = LODPreset.Performance;
            }
            if (GUILayout.Button("Balanced"))
            {
                _settings.ApplyPreset(LODPreset.Balanced);
                _selectedPreset = LODPreset.Balanced;
            }
            if (GUILayout.Button("Quality"))
            {
                _settings.ApplyPreset(LODPreset.Quality);
                _selectedPreset = LODPreset.Quality;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Mobile Low"))
            {
                _settings.ApplyPreset(LODPreset.MobileLowEnd);
                _selectedPreset = LODPreset.MobileLowEnd;
            }
            if (GUILayout.Button("Mobile High"))
            {
                _settings.ApplyPreset(LODPreset.MobileHighEnd);
                _selectedPreset = LODPreset.MobileHighEnd;
            }
            if (GUILayout.Button("VR"))
            {
                _settings.ApplyPreset(LODPreset.VR);
                _selectedPreset = LODPreset.VR;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();

            EditorGUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
        }

        #endregion

        #region Utility Methods

        private void DrawSectionHeader(string title)
        {
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        #endregion
    }
}
