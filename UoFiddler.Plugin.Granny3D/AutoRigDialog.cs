using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Assimp;
using OpenTK.Graphics.OpenGL;
using OpenTK.Mathematics;
using OpenTK.WinForms;

namespace UoFiddler.Plugin.Granny3D
{
    public class AutoRigDialog : Form
    {
        public class JointMarker
        {
            public string BoneName { get; set; } = string.Empty;
            public string DisplayName { get; set; } = string.Empty;
            public Vector3 Position { get; set; }
            public Vector3 RotationDegrees { get; set; } = Vector3.Zero; // X = Roll (Torsion), Y = Pitch, Z = Yaw
            public Color Color { get; set; } = Color.Cyan;
            public string? ParentName { get; set; }
            public string? SymmetricBoneName { get; set; }
            public bool IsSnapped { get; set; } = false;
        }

        private readonly string _basePath;
        private string? _currentModelPath;
        private string _outFolder;
        private string _refPath;
        private List<LoadedMesh>? _liveMeshes;
        private List<GrannyBone>? _liveOriginalBones;

        // Mode 2 : Adaptation au corps cible (Morphing & Aimantation)
        private bool _isClothingAdaptMode = false;
        private bool _snapToTargetJoints = true;
        private float _snapDistance = 0.06f; // Rayon d'aimantation en mètres (6 cm)
        private bool _showGhostTargetBody = true;
        private Vector3[]? _unadaptedBaseVertices;
        private Vector3[]? _unadaptedBaseNormals;
        private Vector3[]? _adaptedVertices;
        private Vector3[]? _adaptedNormals;
        private Vector3[]? _sourceMarkerPositions;
        private Matrix4[]? _sourceBoneWorld;
        private Matrix4[]? _sourceInvBind;
        private int _ghostVao;
        private int _ghostVbo;
        private int _ghostVertexCount;
        private readonly Dictionary<string, Vector3> _targetReferenceJointPositions = new(StringComparer.OrdinalIgnoreCase);

        // UI Morphing & Ghost controls
        private CheckBox chkLiveDeform = null!;
        private CheckBox chkMagnetSnap = null!;
        private CheckBox chkShowGhostBody = null!;
        private Label lblAdaptTip = null!;

        // Visual controls
        private GLControl glControl = null!;
        private ComboBox cbJoints = null!;
        private CheckBox chkSymmetry = null!;
        private CheckBox chkForceAutoSkin = null!;
        private CheckBox chkShowSkeleton = null!;
        private CheckBox chkShowMesh = null!;
        private CheckBox chkWireframe = null!;
        private RadioButton rbMale = null!;
        private RadioButton rbFemale = null!;
        private RadioButton rbCustom = null!;
        private Button btnChooseSkeleton = null!;
        private Label lblSkeletonName = null!;
        private string _customSkeletonPath = string.Empty;
        private string _customSkeletonName = string.Empty;
        private bool _isInternalSkeletonSwitch = false;
        private NumericUpDown nudX = null!;
        private NumericUpDown nudY = null!;
        private NumericUpDown nudZ = null!;
        private NumericUpDown nudRoll = null!;
        private NumericUpDown nudPitch = null!;
        private NumericUpDown nudYaw = null!;
        private Panel pnlRotControls = null!;
        private Panel pnlRotBtns = null!;
        private Label lblRotTip = null!;
        private NumericUpDown nudScale = null!;
        private Label lblModelInfo = null!;
        private Label lblBoundsInfo = null!;
        private ComboBox cbAnimTest = null!;
        private Button btnPlayAnim = null!;
        private Button btnStopAnim = null!;
        private Button btnPoseHumanTPose = null!;
        private Button btnFreezeAnimPose = null!;
        private TrackBar tbAnimScrub = null!;
        private Button btnValidate = null!;
        private TrackBar tbFingerFlex = null!;
        private Label lblFingerFlex = null!;
        private float _fingerFlexAmount = 0.0f;

        // 3D Scene / GL State
        private int _shaderMeshProg;
        private int _shaderLineProg;
        private int _meshVao;
        private int _meshVbo;
        private int _meshVertexCount;
        private int _boneVao;
        private int _boneVbo;
        private bool _meshNeedsUpload = false;

        // Raw geometry (from file or live scene) before user transforms
        private Vector3[]? _rawVertices;
        private Vector3[]? _rawNormals;
        private Vector2[]? _rawUVs;
        private int[]? _indices;
        private VertexInfluence[][]? _rawSkin;

        // Baked geometry (after user transform: scale, rotation, offset, mirror)
        private Vector3[]? _baseVertices;
        private Vector3[]? _baseNormals;
        private float[]? _interleaved;
        private float[]? _animatedInterleaved;
        private GrannyModelFile? _previewModel;
        private string? _textureName;
        private string? _normalMapName;

        // Transform parameters
        public enum RigTransformTarget
        {
            Mesh,
            Skeleton,
            Both
        }

        private RigTransformTarget _currentTransformTarget = RigTransformTarget.Both;
        private Button btnTargetMesh = null!;
        private Button btnTargetSkeleton = null!;
        private Button btnTargetBoth = null!;
        private Label lblNudge = null!;
        private Label lblScale = null!;

        // Flag to track whether loaded model has its own rig
        private bool _hasImportedRig = false;
        private List<GrannyBone>? _ghostRefBones = null;
        private bool _showGhostSkeleton = false;
        private string _ghostSkeletonName = "";
        private string _ghostSkeletonPath = "";
        private CheckBox chkShowGhostSkeleton = null!;
        private bool _liveDeformMeshWithBones = false;

        private float _scale = 1.0f;
        private float _rotX = 0f;
        private float _rotY = 0f;
        private float _rotZ = 0f;
        private bool _mirrorX = false;
        private Vector3 _offset = Vector3.Zero;
        private bool _isInternalScaleChange = false;

        // Joint markers list
        public enum RigViewMode
        {
            Front,   // Vue de Face: Z/X
            Profile, // Vue de Profil: Z/Y
            Back,    // Vue Dos: Z/X
            Free3D   // 3D Libre
        }

        private RigViewMode _currentViewMode = RigViewMode.Front;
        private Button btnVueFace = null!;
        private Button btnVueProfil = null!;
        private Button btnVueDos = null!;
        private Button btnVue3D = null!;
        private bool _isUpdatingNud = false;
        private Vector3 _dragStartMarkerPos = Vector3.Zero;
        private Vector3 _dragGrabOffset = Vector3.Zero;

        // Undo / Redo System
        private class RigUndoState
        {
            public struct MarkerState
            {
                public string BoneName;
                public string DisplayName;
                public Vector3 Position;
                public Vector3 RotationDegrees;
                public Color Color;
                public string? ParentName;
                public string? SymmetricBoneName;
            }

            public List<MarkerState> Markers { get; set; } = new();
            public int SelectedIndex { get; set; } = -1;
            public List<int> SelectedIndices { get; set; } = new();

            public float Scale { get; set; } = 1.0f;
            public float RotX { get; set; } = 0f;
            public float RotY { get; set; } = 0f;
            public float RotZ { get; set; } = 0f;
            public bool MirrorX { get; set; } = false;
            public Vector3 Offset { get; set; } = Vector3.Zero;

            public string RefPath { get; set; } = string.Empty;
            public string CustomSkeletonPath { get; set; } = string.Empty;
            public string CustomSkeletonName { get; set; } = string.Empty;
            public bool IsMale { get; set; }
            public bool IsFemale { get; set; }
            public bool IsCustom { get; set; }

            public VertexInfluence[][]? RawSkin { get; set; }

            public string ActionName { get; set; } = string.Empty;
        }

        private readonly List<RigUndoState> _undoList = new();
        private readonly List<RigUndoState> _redoList = new();
        private const int MaxUndoSteps = 60;
        private bool _isApplyingUndoRedo = false;
        private RigUndoState? _dragUndoState = null;
        private RigUndoState? _nudPendingUndoState = null;
        private System.Windows.Forms.Timer? _nudDebounceTimer;
        private Button btnUndo = null!;
        private Button btnRedo = null!;

        private readonly List<JointMarker> _markers = new();
        private int _selectedMarkerIndex = -1;
        private readonly HashSet<int> _selectedMarkerIndices = new();
        private readonly Dictionary<int, Vector3> _dragStartMarkerPositions = new();
        private bool _isBoxSelecting = false;
        private Point _boxSelectStart;
        private Point _boxSelectCurrent;
        private bool _isDraggingMarker = false;
        private Vector3 _dragPlanePoint;
        private Vector3 _dragPlaneNormal;
        private Point _lastMousePos;
        private bool _isOrbiting = false;
        private bool _isPanning = false;

        // Camera
        private Vector3 _cameraTarget = new Vector3(0, 0, 1.0f);
        private float _cameraYaw = 0.0f; // degrees (0 = front)
        private float _cameraPitch = 0.0f; // degrees (0 = front level)
        private float _cameraDist = 2.8f;
        private float _cameraDefaultDist = 2.8f;
        private float _cameraMaxDist = 30f;
        private float CamNear => Math.Max(0.05f, _cameraDist * 0.02f);
        private float CamFar => Math.Max(100f, _cameraDist * 60f);
        private Vector3 _cameraPan = Vector3.Zero;

        // Multi-mesh preservation structures
        public class RawPartData
        {
            public string Name { get; set; } = string.Empty;
            public string MaterialName { get; set; } = string.Empty;
            public Vector3 Color { get; set; } = new Vector3(0.72f, 0.66f, 0.55f);
            public string TextureName { get; set; } = string.Empty;
            public string NormalMapName { get; set; } = string.Empty;
            public Vector3[] RawVertices { get; set; } = Array.Empty<Vector3>();
            public Vector3[] RawNormals { get; set; } = Array.Empty<Vector3>();
            public Vector2[] UVs { get; set; } = Array.Empty<Vector2>();
            public int[] Indices { get; set; } = Array.Empty<int>();
            public VertexInfluence[][]? Skin { get; set; }
        }

        public class RigMarkerTemplate
        {
            public string BoneName { get; set; } = string.Empty;
            public float PosX { get; set; }
            public float PosY { get; set; }
            public float PosZ { get; set; }
            public float Roll { get; set; }
            public float Pitch { get; set; }
            public float Yaw { get; set; }
        }

        public class VertexWeightEntry
        {
            public int BoneId { get; set; }
            public string? BoneName { get; set; }
            public float Weight { get; set; }
        }

        public class RigTemplateFile
        {
            public string TemplateName { get; set; } = string.Empty;
            public string SkeletonType { get; set; } = string.Empty;
            public DateTime CreatedAt { get; set; } = DateTime.Now;
            public List<RigMarkerTemplate> Markers { get; set; } = new();
            public int VertexCount { get; set; }
            public List<List<VertexWeightEntry>>? SkinWeights { get; set; }
        }

        private bool _hasManualSkinWeights = false;
        private bool _isSkeletonLockedToTarget = false;

        private CheckBox chkHeatmap = null!;
        private CheckBox chkWeightBrush = null!;
        private FlowLayoutPanel pnlBrushControls = null!;
        private ComboBox cmbBrushMode = null!;
        private NumericUpDown nudBrushRadius = null!;
        private NumericUpDown nudBrushPower = null!;
        private CheckBox chkBrushMirror = null!;
        private Label lblBrushBone = null!;

        private bool _isPaintingWeights = false;
        private Vector3 _brush3DPos = Vector3.Zero;
        private bool _hasBrush3DHit = false;
        private Vector3[]? _animBaseVertices;
        private int _brushClosestVertex = -1;
        private int[]? _symmetricVertexMap;
        private Button btnBrushPipette = null!;
        private bool _isPipetteActive = false;
        private int _colorVbo;

        private class AnimTestItem
        {
            public string DisplayName { get; set; } = string.Empty;
            public string? FilePath { get; set; }
            public GrannyAnimation? PreloadedAnim { get; set; }
            public int FbxAnimIndex { get; set; } = 0;

            public override string ToString() => DisplayName;
        }

        private readonly List<RawPartData> _rawParts = new();
        private readonly List<GrannyModelPart> _modelParts = new();
        private GrannyAnimation? _activeSceneAnim;
        private string? _activeSceneAnimPath;

        // Animation preview
        private GrannyAnimation? _testAnim;
        private System.Windows.Forms.Timer? _animTimer;
        private float _animTime = 0.0f;
        private bool _isPlayingAnim = false;
        private bool _isAnimTesting = false;
        private Matrix4[]? _boneWorldMatrices;
        private List<GrannyBone> _refBones = new();

        public string? GeneratedCharPath { get; private set; }

        public AutoRigDialog(string? initialModelPath, string basePath, string? initialOutFolder = null, List<LoadedMesh>? liveMeshes = null, GrannyAnimation? activeAnim = null, string? activeAnimPath = null)
        {
            _currentModelPath = initialModelPath;
            _basePath = basePath ?? string.Empty;
            string othersFolder = Path.Combine(_basePath, "Others");
            if (!Directory.Exists(othersFolder)) Directory.CreateDirectory(othersFolder);

            // Redirige automatiquement vers Others si outFolder est vide ou pointe vers Meshs custom
            if (string.IsNullOrEmpty(initialOutFolder) ||
                initialOutFolder.IndexOf("Meshs custom", StringComparison.OrdinalIgnoreCase) >= 0 ||
                initialOutFolder.IndexOf("Mesh custom", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _outFolder = othersFolder;
            }
            else
            {
                _outFolder = initialOutFolder;
            }

            _liveMeshes = liveMeshes;
            _activeSceneAnim = activeAnim;
            _activeSceneAnimPath = activeAnimPath;

            string maleRef = Path.Combine(_basePath, "Humans", "H_Male_Lod2.grn");
            string femaleRef = Path.Combine(_basePath, "Humans", "H_Female_Lod2.grn");
            if (!File.Exists(maleRef)) maleRef = Path.Combine(Granny3DControl.BasePath, "Humans", "H_Male_Lod2.grn");
            if (!File.Exists(femaleRef)) femaleRef = Path.Combine(Granny3DControl.BasePath, "Humans", "H_Female_Lod2.grn");
            _refPath = File.Exists(maleRef) ? maleRef : femaleRef;

            InitializeDefaultMarkers();
            InitializeComponentCustom();
            LoadReferenceBones();
            PopulateTestAnimations();

            // 1) Si initialModelPath est spécifié et est un fichier .char, charger prioritairement le modèle et son rig !
            if (!string.IsNullOrEmpty(_currentModelPath) && Path.GetExtension(_currentModelPath).Equals(".char", StringComparison.OrdinalIgnoreCase) && File.Exists(_currentModelPath))
            {
                LoadModelFile(_currentModelPath);
            }
            // 2) Sinon si liveMeshes est présent dans la scène active d'UOFiddler, le charger directement
            else if (_liveMeshes != null && _liveMeshes.Count > 0 && _liveMeshes.Any(m => m.BaseVertices != null && m.BaseVertices.Length > 0))
            {
                LoadFromLiveMeshes(_liveMeshes);
            }
            // 3) Sinon charger le fichier spécifié
            else if (!string.IsNullOrEmpty(_currentModelPath) && File.Exists(_currentModelPath))
            {
                LoadModelFile(_currentModelPath);
            }

            EnsurePreviewModel();
            // Le squelette de créature n'est connu qu'après le chargement : relister les actions.
            PopulateTestAnimations();
            FrameCameraOnMesh();
        }

        private void FrameCameraOnMesh()
        {
            if (_baseVertices == null || _baseVertices.Length == 0) return;
            var mn = new Vector3(float.MaxValue);
            var mx = new Vector3(float.MinValue);
            foreach (var v in _baseVertices)
            {
                mn = Vector3.ComponentMin(mn, v);
                mx = Vector3.ComponentMax(mx, v);
            }
            var size = mx - mn;
            float radius = Math.Max(0.1f, Math.Max(size.X, Math.Max(size.Y, size.Z)));
            _cameraTarget = (mn + mx) * 0.5f;
            _cameraPan = Vector3.Zero;
            // Créatures en grandes unités : la caméra doit s'adapter à l'échelle réelle.
            _cameraDefaultDist = Math.Max(0.3f, radius * 1.8f);
            _cameraMaxDist = Math.Max(30f, _cameraDefaultDist * 10f);
            _cameraDist = _cameraDefaultDist;
            glControl?.Invalidate();
        }

        private void InitializeDefaultMarkers()
        {
            _markers.Clear();

            // Anatomical markers corresponding to UO Biped key joints (pivots d'articulation)
            _markers.Add(new JointMarker { BoneName = "Bip01 Head", DisplayName = Localization.Tr("marker_head", "Tête (Pivot nuque / base crâne)"), Position = new Vector3(0.0f, 0.029f, 1.441f), Color = Color.FromArgb(255, 140, 0), ParentName = "Bip01 Neck" });
            _markers.Add(new JointMarker { BoneName = "Bip01 Neck", DisplayName = Localization.Tr("marker_neck", "Cou (Pivot base cou / haut sternum)"), Position = new Vector3(0.0f, 0.032f, 1.369f), Color = Color.FromArgb(255, 215, 0), ParentName = "Bip01 Spine2" });
            _markers.Add(new JointMarker { BoneName = "Bip01 Spine2", DisplayName = Localization.Tr("marker_chest", "Poitrine / Cage Thoracique"), Position = new Vector3(0.0f, 0.041f, 1.214f), Color = Color.FromArgb(124, 252, 0), ParentName = "Bip01 Spine1" });
            _markers.Add(new JointMarker { BoneName = "Bip01 Spine", DisplayName = Localization.Tr("marker_spine", "Abdomen (Taille / nombril)"), Position = new Vector3(0.0f, 0.037f, 1.021f), Color = Color.FromArgb(50, 205, 50), ParentName = "Bip01 Pelvis" });
            _markers.Add(new JointMarker { BoneName = "Bip01 Pelvis", DisplayName = Localization.Tr("marker_pelvis", "Bassin / Hanches (Pelvis)"), Position = new Vector3(0.0f, 0.037f, 0.937f), Color = Color.FromArgb(0, 206, 209), ParentName = null });

            // Right Arm (Vue de face = Écran Gauche, X < 0)
            _markers.Add(new JointMarker { BoneName = "Bip01 R Clavicle", DisplayName = Localization.Tr("marker_r_clavicle", "Clavicule D (Écran Gauche)"), Position = new Vector3(-0.042f, 0.031f, 1.339f), Color = Color.FromArgb(255, 69, 0), ParentName = "Bip01 Spine2", SymmetricBoneName = "Bip01 L Clavicle" });
            _markers.Add(new JointMarker { BoneName = "Bip01 R UpperArm", DisplayName = Localization.Tr("marker_r_upperarm", "Épaule D (Écran Gauche)"), Position = new Vector3(-0.160f, 0.038f, 1.336f), Color = Color.FromArgb(220, 20, 60), ParentName = "Bip01 R Clavicle", SymmetricBoneName = "Bip01 L UpperArm" });
            _markers.Add(new JointMarker { BoneName = "Bip01 R Forearm", DisplayName = Localization.Tr("marker_r_forearm", "Coude D (Écran Gauche)"), Position = new Vector3(-0.380f, 0.031f, 1.335f), Color = Color.FromArgb(205, 92, 92), ParentName = "Bip01 R UpperArm", SymmetricBoneName = "Bip01 L Forearm" });
            _markers.Add(new JointMarker { BoneName = "Bip01 R Hand", DisplayName = Localization.Tr("marker_r_hand", "Poignet D (Écran Gauche)"), Position = new Vector3(-0.580f, 0.003f, 1.332f), Color = Color.FromArgb(255, 99, 71), ParentName = "Bip01 R Forearm", SymmetricBoneName = "Bip01 L Hand" });
            _markers.Add(new JointMarker { BoneName = "Bip01 R Finger0", DisplayName = Localization.Tr("marker_r_thumb", "Pouce D (Écran Gauche)"), Position = new Vector3(-0.621f, -0.032f, 1.324f), Color = Color.FromArgb(255, 140, 0), ParentName = "Bip01 R Hand", SymmetricBoneName = "Bip01 L Finger0" });
            _markers.Add(new JointMarker { BoneName = "Bip01 R Finger1", DisplayName = Localization.Tr("marker_r_fingers", "Doigts D (Écran Gauche)"), Position = new Vector3(-0.655f, -0.013f, 1.327f), Color = Color.FromArgb(0, 206, 209), ParentName = "Bip01 R Hand", SymmetricBoneName = "Bip01 L Finger1" });

            // Left Arm (Vue de face = Écran Droite, X > 0)
            _markers.Add(new JointMarker { BoneName = "Bip01 L Clavicle", DisplayName = Localization.Tr("marker_l_clavicle", "Clavicule G (Écran Droite)"), Position = new Vector3(0.042f, 0.031f, 1.339f), Color = Color.FromArgb(30, 144, 255), ParentName = "Bip01 Spine2", SymmetricBoneName = "Bip01 R Clavicle" });
            _markers.Add(new JointMarker { BoneName = "Bip01 L UpperArm", DisplayName = Localization.Tr("marker_l_upperarm", "Épaule G (Écran Droite)"), Position = new Vector3(0.160f, 0.038f, 1.336f), Color = Color.FromArgb(65, 105, 225), ParentName = "Bip01 L Clavicle", SymmetricBoneName = "Bip01 R UpperArm" });
            _markers.Add(new JointMarker { BoneName = "Bip01 L Forearm", DisplayName = Localization.Tr("marker_l_forearm", "Coude G (Écran Droite)"), Position = new Vector3(0.380f, 0.031f, 1.335f), Color = Color.FromArgb(100, 149, 237), ParentName = "Bip01 L UpperArm", SymmetricBoneName = "Bip01 R Forearm" });
            _markers.Add(new JointMarker { BoneName = "Bip01 L Hand", DisplayName = Localization.Tr("marker_l_hand", "Poignet G (Écran Droite)"), Position = new Vector3(0.580f, 0.003f, 1.332f), Color = Color.FromArgb(0, 191, 255), ParentName = "Bip01 L Forearm", SymmetricBoneName = "Bip01 R Hand" });
            _markers.Add(new JointMarker { BoneName = "Bip01 L Finger0", DisplayName = Localization.Tr("marker_l_thumb", "Pouce G (Écran Droite)"), Position = new Vector3(0.621f, -0.032f, 1.324f), Color = Color.FromArgb(255, 191, 0), ParentName = "Bip01 L Hand", SymmetricBoneName = "Bip01 R Finger0" });
            _markers.Add(new JointMarker { BoneName = "Bip01 L Finger1", DisplayName = Localization.Tr("marker_l_fingers", "Doigts G (Écran Droite)"), Position = new Vector3(0.655f, -0.013f, 1.327f), Color = Color.FromArgb(0, 255, 255), ParentName = "Bip01 L Hand", SymmetricBoneName = "Bip01 R Finger1" });

            // Right Leg (Vue de face = Écran Gauche, X < 0)
            _markers.Add(new JointMarker { BoneName = "Bip01 R Thigh", DisplayName = Localization.Tr("marker_r_thigh", "Hanche D (Écran Gauche)"), Position = new Vector3(-0.086f, 0.037f, 0.900f), Color = Color.FromArgb(218, 112, 214), ParentName = "Bip01 Pelvis", SymmetricBoneName = "Bip01 L Thigh" });
            _markers.Add(new JointMarker { BoneName = "Bip01 R Calf", DisplayName = Localization.Tr("marker_r_calf", "Genou D (Écran Gauche)"), Position = new Vector3(-0.092f, 0.041f, 0.500f), Color = Color.FromArgb(186, 85, 211), ParentName = "Bip01 R Thigh", SymmetricBoneName = "Bip01 L Calf" });
            _markers.Add(new JointMarker { BoneName = "Bip01 R Foot", DisplayName = Localization.Tr("marker_r_foot", "Cheville D (Écran Gauche)"), Position = new Vector3(-0.097f, 0.070f, 0.100f), Color = Color.FromArgb(255, 105, 180), ParentName = "Bip01 R Calf", SymmetricBoneName = "Bip01 L Foot" });

            // Left Leg (Vue de face = Écran Droite, X > 0)
            _markers.Add(new JointMarker { BoneName = "Bip01 L Thigh", DisplayName = Localization.Tr("marker_l_thigh", "Hanche G (Écran Droite)"), Position = new Vector3(0.086f, 0.037f, 0.900f), Color = Color.FromArgb(72, 209, 204), ParentName = "Bip01 Pelvis", SymmetricBoneName = "Bip01 R Thigh" });
            _markers.Add(new JointMarker { BoneName = "Bip01 L Calf", DisplayName = Localization.Tr("marker_l_calf", "Genou G (Écran Droite)"), Position = new Vector3(0.092f, 0.041f, 0.500f), Color = Color.FromArgb(32, 178, 170), ParentName = "Bip01 L Thigh", SymmetricBoneName = "Bip01 R Calf" });
            _markers.Add(new JointMarker { BoneName = "Bip01 L Foot", DisplayName = Localization.Tr("marker_l_foot", "Cheville G (Écran Droite)"), Position = new Vector3(0.097f, 0.070f, 0.100f), Color = Color.FromArgb(0, 139, 139), ParentName = "Bip01 L Calf", SymmetricBoneName = "Bip01 R Foot" });

            RefreshJointsCombo();
        }

        private void RefreshJointsCombo()
        {
            if (cbJoints == null) return;
            cbJoints.Items.Clear();
            foreach (var m in _markers) cbJoints.Items.Add(m.DisplayName);
            if (_selectedMarkerIndex >= 0 && _selectedMarkerIndex < cbJoints.Items.Count)
                cbJoints.SelectedIndex = _selectedMarkerIndex;
            else if (cbJoints.Items.Count > 0)
                cbJoints.SelectedIndex = 0;

            _selectedMarkerIndices.Clear();
            if (_selectedMarkerIndex >= 0) _selectedMarkerIndices.Add(_selectedMarkerIndex);
        }

        private void InitializeComponentCustom()
        {
            Text = Localization.Tr("rig_title", "⚡ Convert/create rig to UO (Rig Studio)");
            Size = new Size(1500, 960);
            MinimumSize = new Size(1100, 750);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(26, 26, 28);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

            // Split Container: Left = 3D Viewport, Right = Sidebar Controls
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel2,
                IsSplitterFixed = false,
                SplitterWidth = 6,
                BackColor = Color.FromArgb(50, 50, 54)
            };

            // ---- Left: 3D Viewport ----
            var pnlViewHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(18, 18, 20) };

            // Camera presets floating toolbar
            var pnlCamTools = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(0, 36),
                WrapContents = true,
                BackColor = Color.FromArgb(22, 22, 24),
                Padding = new Padding(6, 4, 6, 4)
            };

            Button CreateCamBtn(string text, Action onClick)
            {
                var b = new Button
                {
                    Text = text,
                    Height = 28,
                    AutoSize = true,
                    BackColor = Color.FromArgb(45, 45, 48),
                    ForeColor = Color.Gainsboro,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                    Margin = new Padding(2, 2, 2, 2)
                };
                b.FlatAppearance.BorderColor = Color.FromArgb(65, 65, 70);
                b.Click += (s, e) => { onClick(); glControl.Invalidate(); };
                return b;
            }

            btnVueFace = CreateCamBtn(Localization.Tr("cam_front", "👁 Vue Face (Z/X)"), () => SetViewMode(RigViewMode.Front));
            btnVueProfil = CreateCamBtn(Localization.Tr("cam_profile", "👁 Vue Profil (Z/Y)"), () => SetViewMode(RigViewMode.Profile));
            btnVueDos = CreateCamBtn(Localization.Tr("cam_back", "👁 Vue Dos"), () => SetViewMode(RigViewMode.Back));
            btnVue3D = CreateCamBtn(Localization.Tr("cam_3d", "🎥 3D Persp"), () => SetViewMode(RigViewMode.Free3D));

            pnlCamTools.Controls.Add(btnVueFace);
            pnlCamTools.Controls.Add(btnVueProfil);
            pnlCamTools.Controls.Add(btnVueDos);
            pnlCamTools.Controls.Add(btnVue3D);
            { _cameraDist = _cameraDefaultDist; _cameraPan = Vector3.Zero; }
            UpdateViewButtonsUI();

            btnUndo = CreateCamBtn(Localization.Tr("btn_undo", "↩ Annuler (Ctrl+Z)"), () => PerformUndo());
            btnUndo.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnRedo = CreateCamBtn(Localization.Tr("btn_redo", "↪ Rétablir (Ctrl+Y)"), () => PerformRedo());
            btnRedo.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            pnlCamTools.Controls.Add(btnUndo);
            pnlCamTools.Controls.Add(btnRedo);
            UpdateUndoRedoButtons();

            chkWireframe = new CheckBox
            {
                Text = Localization.Tr("chk_wireframe", "Fil de fer"),
                ForeColor = Color.Gainsboro,
                AutoSize = true,
                Margin = new Padding(12, 6, 0, 0)
            };
            chkWireframe.CheckedChanged += (s, e) => glControl.Invalidate();
            pnlCamTools.Controls.Add(chkWireframe);

            chkShowSkeleton = new CheckBox
            {
                Text = Localization.Tr("chk_skeleton", "Squelette"),
                Checked = true,
                ForeColor = Color.LimeGreen,
                AutoSize = true,
                Margin = new Padding(12, 6, 0, 0)
            };
            chkShowSkeleton.CheckedChanged += (s, e) => glControl.Invalidate();
            pnlCamTools.Controls.Add(chkShowSkeleton);

            chkShowMesh = new CheckBox
            {
                Text = Localization.Tr("chk_mesh", "Modèle 3D"),
                Checked = true,
                ForeColor = Color.DeepSkyBlue,
                AutoSize = true,
                Margin = new Padding(12, 6, 0, 0)
            };
            chkShowMesh.CheckedChanged += (s, e) => glControl.Invalidate();
            pnlCamTools.Controls.Add(chkShowMesh);

            chkHeatmap = new CheckBox
            {
                Text = Localization.Tr("cam_chk_heatmap", "🎨 Heatmap (Poids)"),
                Checked = false,
                ForeColor = Color.Yellow,
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Margin = new Padding(12, 6, 0, 0)
            };
            chkHeatmap.CheckedChanged += (s, e) =>
            {
                if (chkHeatmap.Checked)
                {
                    UpdateHeatmapColors();
                }
                glControl.Invalidate();
            };
            pnlCamTools.Controls.Add(chkHeatmap);

            chkWeightBrush = new CheckBox
            {
                Text = Localization.Tr("brush_chk_toggle", "🖌️ Pinceau Poids"),
                Checked = false,
                ForeColor = Color.Orange,
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Margin = new Padding(12, 6, 0, 0)
            };

            pnlBrushControls = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0),
                Padding = new Padding(0),
                Visible = false
            };

            cmbBrushMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.Gold,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Width = 115,
                Margin = new Padding(8, 4, 0, 0)
            };
            cmbBrushMode.Items.AddRange(new object[] {
                "➕ Ajouter (+)",
                "➖ Gommer (-)",
                "〰 Lisser",
                "🎯 Remplacer (=)"
            });
            cmbBrushMode.SelectedIndex = 0;

            var lblRadius = new Label
            {
                Text = Localization.Tr("rig_brush_radius", "Rayon :"),
                ForeColor = Color.Gainsboro,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(8, 7, 0, 0)
            };
            nudBrushRadius = new NumericUpDown
            {
                DecimalPlaces = 3,
                Minimum = 0.002m,
                Maximum = 2.00m,
                Increment = 0.005m,
                Value = 0.10m,
                Width = 55,
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.Gainsboro,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(2, 4, 0, 0)
            };

            var lblPower = new Label
            {
                Text = Localization.Tr("rig_brush_strength", "Force :"),
                ForeColor = Color.Gainsboro,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(8, 7, 0, 0)
            };
            nudBrushPower = new NumericUpDown
            {
                DecimalPlaces = 2,
                Minimum = 0.05m,
                Maximum = 1.00m,
                Increment = 0.05m,
                Value = 0.25m,
                Width = 55,
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.Gainsboro,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(2, 4, 0, 0)
            };

            chkBrushMirror = new CheckBox
            {
                Text = Localization.Tr("rig_brush_sym_x", "⮃ Symétrie X"),
                Checked = true,
                ForeColor = Color.SkyBlue,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(8, 6, 0, 0)
            };

            lblBrushBone = new Label
            {
                Text = Localization.Tr("rig_brush_bone_none", "🦴 Os: (Sélectionnez une croix)"),
                ForeColor = Color.PaleGreen,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Margin = new Padding(10, 7, 0, 0)
            };

            chkWeightBrush.CheckedChanged += (s, e) =>
            {
                pnlBrushControls.Visible = chkWeightBrush.Checked;
                if (chkWeightBrush.Checked)
                {
                    if (!chkHeatmap.Checked) chkHeatmap.Checked = true;
                    UpdateBrushActiveBoneLabel();
                }
                glControl.Invalidate();
            };

            btnBrushPipette = new Button
            {
                Text = Localization.Tr("rig_brush_pipette", "💧 Pipette (Alt+Clic)"),
                AutoSize = true,
                BackColor = Color.FromArgb(35, 35, 45),
                ForeColor = Color.Cyan,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(8, 4, 0, 0),
                Cursor = Cursors.Hand
            };
            btnBrushPipette.FlatAppearance.BorderColor = Color.DarkCyan;
            btnBrushPipette.Click += (s, e) =>
            {
                _isPipetteActive = !_isPipetteActive;
                btnBrushPipette.BackColor = _isPipetteActive ? Color.FromArgb(80, 80, 20) : Color.FromArgb(35, 35, 45);
                btnBrushPipette.ForeColor = _isPipetteActive ? Color.Yellow : Color.Cyan;
            };

            pnlBrushControls.Controls.Add(cmbBrushMode);
            pnlBrushControls.Controls.Add(lblRadius);
            pnlBrushControls.Controls.Add(nudBrushRadius);
            pnlBrushControls.Controls.Add(lblPower);
            pnlBrushControls.Controls.Add(nudBrushPower);
            pnlBrushControls.Controls.Add(chkBrushMirror);
            pnlBrushControls.Controls.Add(btnBrushPipette);
            pnlBrushControls.Controls.Add(lblBrushBone);

            pnlCamTools.Controls.Add(chkWeightBrush);
            pnlCamTools.Controls.Add(pnlBrushControls);

            glControl = new GLControl
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(18, 18, 20)
            };
            glControl.Paint += GlControl_Paint;
            glControl.Resize += (s, e) => glControl.Invalidate();
            glControl.MouseDown += GlControl_MouseDown;
            glControl.MouseMove += GlControl_MouseMove;
            glControl.MouseUp += GlControl_MouseUp;
            glControl.MouseWheel += GlControl_MouseWheel;

            pnlViewHost.Controls.Add(glControl);
            pnlViewHost.Controls.Add(pnlCamTools);
            split.Panel1.Controls.Add(pnlViewHost);

            // ---- Right: Sidebar Tools ----
            var pnlSidebar = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.FromArgb(30, 30, 32),
                Padding = new Padding(12)
            };

            // 1. Source Model Group
            var grpSource = new GroupBox
            {
                Text = Localization.Tr("rig_grp_source", "1. Modèle 3D Source (Actif / Importé)"),
                Dock = DockStyle.Top,
                Height = 135,
                ForeColor = Color.Gold,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Padding = new Padding(10)
            };

            var pnlSourceBtns = new Panel { Dock = DockStyle.Top, Height = 34 };
            var btnBrowseModel = new Button
            {
                Text = Localization.Tr("rig_btn_browse", "📂 Ouvrir un autre modèle 3D…"),
                Location = new Point(0, 2),
                Width = 240,
                Height = 30,
                BackColor = Color.FromArgb(50, 50, 55),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnBrowseModel.Click += (s, e) => BrowseModelFile();

            var btnReloadActive = new Button
            {
                Text = Localization.Tr("rig_btn_reload_preview", "🔄 Recharger la preview active"),
                Location = new Point(246, 2),
                Width = 220,
                Height = 30,
                BackColor = Color.FromArgb(35, 70, 95),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnReloadActive.Click += (s, e) =>
            {
                if (_liveMeshes != null && _liveMeshes.Count > 0)
                {
                    LoadFromLiveMeshes(_liveMeshes);
                }
                else if (!string.IsNullOrEmpty(_currentModelPath) && File.Exists(_currentModelPath))
                {
                    LoadModelFile(_currentModelPath);
                }
            };

            pnlSourceBtns.Controls.Add(btnBrowseModel);
            pnlSourceBtns.Controls.Add(btnReloadActive);

            lblModelInfo = new Label
            {
                Text = Localization.Tr("rig_lbl_loading_model", "Chargement du modèle…"),
                Dock = DockStyle.Fill,
                ForeColor = Color.Gainsboro,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft
            };

            grpSource.Controls.Add(lblModelInfo);
            grpSource.Controls.Add(pnlSourceBtns);

            // 2. Transform & Orientation Group
            var grpTransform = new GroupBox
            {
                Text = Localization.Tr("rig_grp_transform", "2. Orientation, Échelle & Déplacement"),
                Dock = DockStyle.Top,
                Height = 320,
                ForeColor = Color.DeepSkyBlue,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Padding = new Padding(10)
            };

            var pnlTransformInner = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoScroll = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            Button CreateTBtn(string text, Color bg, Action onClick)
            {
                var b = new Button
                {
                    Text = text,
                    Height = 28,
                    AutoSize = true,
                    BackColor = bg,
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Margin = new Padding(3, 3, 3, 3),
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold)
                };
                b.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 75);
                b.Click += (s, e) => onClick();
                return b;
            }

            // Row 0: Target Selector (Mesh vs Skeleton vs Both)
            var pnlTargetMode = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0, 0, 0, 4)
            };
            var lblTarget = new Label
            {
                Text = Localization.Tr("rig_lbl_active_target", "Cible active :"),
                AutoSize = true,
                ForeColor = Color.Gold,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Padding = new Padding(0, 6, 6, 0)
            };
            pnlTargetMode.Controls.Add(lblTarget);

            btnTargetMesh = new Button { Text = Localization.Tr("rig_btn_target_mesh", "👤 Modèle (Mesh)"), Height = 28, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9F, FontStyle.Bold), Margin = new Padding(2, 2, 4, 2) };
            btnTargetSkeleton = new Button { Text = Localization.Tr("rig_btn_target_skel", "🦴 Squelette"), Height = 28, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9F, FontStyle.Bold), Margin = new Padding(2, 2, 4, 2) };
            btnTargetBoth = new Button { Text = Localization.Tr("rig_btn_target_both", "🔗 Modèle + Squelette"), Height = 28, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9F, FontStyle.Bold), Margin = new Padding(2, 2, 4, 2) };

            btnTargetMesh.Click += (s, e) => SetTransformTarget(RigTransformTarget.Mesh);
            btnTargetSkeleton.Click += (s, e) => SetTransformTarget(RigTransformTarget.Skeleton);
            btnTargetBoth.Click += (s, e) => SetTransformTarget(RigTransformTarget.Both);

            pnlTargetMode.Controls.Add(btnTargetMesh);
            pnlTargetMode.Controls.Add(btnTargetSkeleton);
            pnlTargetMode.Controls.Add(btnTargetBoth);
            pnlTransformInner.Controls.Add(pnlTargetMode);
            UpdateTransformTargetUI();

            // Row 1: Fast Alignment
            pnlTransformInner.Controls.Add(CreateTBtn(Localization.Tr("rig_btn_stand_up", "🧘 Redresser Debout (Z-up)"), Color.FromArgb(30, 90, 140), AutoStandUpTarget));
            pnlTransformInner.Controls.Add(CreateTBtn(Localization.Tr("rig_btn_ground", "⚡ Pieds au sol (Z=0) & Centrer"), Color.FromArgb(20, 100, 70), AutoGroundAndCenterTarget));
            pnlTransformInner.Controls.Add(CreateTBtn(Localization.Tr("rig_btn_fit_skel", "⚡ Ajuster taille au squelette (1.75m)"), Color.FromArgb(90, 40, 110), AutoScaleTargetToSkeleton));

            // Row 2: Rotations & Mirror
            pnlTransformInner.Controls.Add(CreateTBtn("↺ Rot X +90°", Color.FromArgb(45, 45, 50), () => RotateTarget(90f, 0, 0)));
            pnlTransformInner.Controls.Add(CreateTBtn("↻ Rot X -90°", Color.FromArgb(45, 45, 50), () => RotateTarget(-90f, 0, 0)));
            pnlTransformInner.Controls.Add(CreateTBtn("↺ Rot Y +90°", Color.FromArgb(45, 45, 50), () => RotateTarget(0, 90f, 0)));
            pnlTransformInner.Controls.Add(CreateTBtn("↻ Rot Y -90°", Color.FromArgb(45, 45, 50), () => RotateTarget(0, -90f, 0)));
            pnlTransformInner.Controls.Add(CreateTBtn("↺ Rot Z +90°", Color.FromArgb(45, 45, 50), () => RotateTarget(0, 0, 90f)));
            pnlTransformInner.Controls.Add(CreateTBtn("↻ Rot Z -90°", Color.FromArgb(45, 45, 50), () => RotateTarget(0, 0, -90f)));
            pnlTransformInner.Controls.Add(CreateTBtn("↺ 180°", Color.FromArgb(45, 45, 50), () => RotateTarget(0, 0, 180f)));
            pnlTransformInner.Controls.Add(CreateTBtn(Localization.Tr("rig_btn_mirror_x", "⇄ Miroir X"), Color.FromArgb(70, 50, 40), ToggleMirrorTarget));

            // Row 3: Position Offset / Nudge
            var pnlNudge = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0, 4, 0, 0)
            };
            lblNudge = new Label { Text = Localization.Tr("rig_lbl_nudge", "Position :"), AutoSize = true, ForeColor = Color.Gainsboro, Padding = new Padding(0, 6, 4, 0) };
            pnlNudge.Controls.Add(lblNudge);
            pnlNudge.Controls.Add(CreateTBtn("X: ◀ -5cm", Color.FromArgb(40, 40, 45), () => NudgeTarget(-0.05f, 0, 0)));
            pnlNudge.Controls.Add(CreateTBtn("▶ +5cm", Color.FromArgb(40, 40, 45), () => NudgeTarget(0.05f, 0, 0)));
            pnlNudge.Controls.Add(CreateTBtn("Y: ▼ -5cm", Color.FromArgb(40, 40, 45), () => NudgeTarget(0, -0.05f, 0)));
            pnlNudge.Controls.Add(CreateTBtn("▲ +5cm", Color.FromArgb(40, 40, 45), () => NudgeTarget(0, 0.05f, 0)));
            pnlNudge.Controls.Add(CreateTBtn("Z: ▼ -5cm", Color.FromArgb(40, 40, 45), () => NudgeTarget(0, 0, -0.05f)));
            pnlNudge.Controls.Add(CreateTBtn("▲ +5cm", Color.FromArgb(40, 40, 45), () => NudgeTarget(0, 0, 0.05f)));
            pnlTransformInner.Controls.Add(pnlNudge);

            // Row 4: Manual scale input
            var pnlScale = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0, 4, 0, 0)
            };
            lblScale = new Label { Text = Localization.Tr("rig_lbl_scale", "Échelle :"), AutoSize = true, ForeColor = Color.Gainsboro, Padding = new Padding(0, 6, 4, 0) };
            nudScale = new NumericUpDown { DecimalPlaces = 4, Minimum = 0.0001m, Maximum = 1000000m, Value = 1.0m, Increment = 0.01m, Width = 85, BackColor = Color.FromArgb(22, 22, 24), ForeColor = Color.White, Margin = new Padding(0, 3, 4, 0) };
            nudScale.ValueChanged += (s, e) => OnMeshScaleChanged();

            pnlScale.Controls.Add(lblScale);
            pnlScale.Controls.Add(nudScale);
            pnlScale.Controls.Add(CreateTBtn("-10%", Color.FromArgb(40, 50, 60), () => ScaleTarget(0.9f)));
            pnlScale.Controls.Add(CreateTBtn("+10%", Color.FromArgb(40, 50, 60), () => ScaleTarget(1.1f)));
            pnlScale.Controls.Add(CreateTBtn("-5%", Color.FromArgb(35, 45, 55), () => ScaleTarget(0.95f)));
            pnlScale.Controls.Add(CreateTBtn("+5%", Color.FromArgb(35, 45, 55), () => ScaleTarget(1.05f)));
            pnlScale.Controls.Add(CreateTBtn("x0.01 (cm→m)", Color.FromArgb(30, 55, 75), () => ScaleTarget(0.01f)));
            pnlScale.Controls.Add(CreateTBtn("x100 (m→cm)", Color.FromArgb(30, 55, 75), () => ScaleTarget(100f)));
            pnlScale.Controls.Add(CreateTBtn("1.0 (Reset)", Color.FromArgb(50, 50, 55), ResetScaleTarget));
            pnlTransformInner.Controls.Add(pnlScale);

            // Row 5: Dimensions display
            lblBoundsInfo = new Label
            {
                Text = Localization.Tr("rig_lbl_calc_bounds", "Dimensions : calcul en cours…"),
                Size = new Size(500, 20),
                ForeColor = Color.LightSkyBlue,
                Margin = new Padding(0, 4, 0, 0)
            };
            pnlTransformInner.Controls.Add(lblBoundsInfo);

            grpTransform.Controls.Add(pnlTransformInner);

            // 3. Skeleton & Rigging Options Group
            var grpSkeleton = new GroupBox
            {
                Text = Localization.Tr("rig_grp_skeleton", "3. Squelette UO (Humains, Monstres, Animaux) & Options"),
                Dock = DockStyle.Top,
                Height = 160,
                ForeColor = Color.LimeGreen,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Padding = new Padding(10)
            };

            rbMale = new RadioButton { Text = Localization.Tr("rig_rb_male", "Homme (H_Male)"), Checked = true, Location = new Point(15, 22), AutoSize = true, ForeColor = Color.Gainsboro, Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
            rbFemale = new RadioButton { Text = Localization.Tr("rig_rb_female", "Femme (H_Female)"), Location = new Point(155, 22), AutoSize = true, ForeColor = Color.Gainsboro, Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
            rbCustom = new RadioButton { Text = Localization.Tr("rig_rb_creature", "Autre créature UO"), Location = new Point(295, 22), AutoSize = true, ForeColor = Color.Gainsboro, Font = new Font("Segoe UI", 9F, FontStyle.Bold) };

            btnChooseSkeleton = new Button
            {
                Text = Localization.Tr("rig_btn_choose_skel", "🔍 Choisir créature..."),
                Location = new Point(455, 19),
                Size = new Size(200, 26),
                BackColor = Color.FromArgb(40, 75, 110),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };

            var btnReplaceWithTargetSkel = new Button
            {
                Text = Localization.Tr("rig_chk_replace_rig", "⚠️ Remplacer rig existant"),
                Location = new Point(455, 48),
                Size = new Size(200, 24),
                BackColor = Color.FromArgb(65, 38, 42),
                ForeColor = Color.LightCoral,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold)
            };
            btnReplaceWithTargetSkel.FlatAppearance.BorderColor = Color.FromArgb(100, 55, 60);
            btnReplaceWithTargetSkel.Click += (s, e) =>
            {
                if (!_hasImportedRig) return;
                var res = MessageBox.Show(
                    "Attention : Cela va écraser le squelette et le skinning d'origine du modèle pour repartir de zéro sur le squelette UO sélectionné.\n\nVoulez-vous continuer ?",
                    "Remplacer le squelette", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (res != DialogResult.Yes) return;

                _hasImportedRig = false;
                if (rbMale.Checked) OnSkeletonChanged(false);
                else if (rbFemale.Checked) OnSkeletonChanged(true);
                else if (rbCustom.Checked) OnSkeletonChangedCreature(_customSkeletonPath, _customSkeletonName);
            };

            lblSkeletonName = new Label
            {
                Text = Localization.Tr("rig_lbl_skel_male", "Squelette actif : Homme (H_Male_Lod2.grn)"),
                Location = new Point(15, 50),
                Size = new Size(430, 20),
                ForeColor = Color.LightGreen,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Italic)
            };

            rbMale.CheckedChanged += (s, e) =>
            {
                if (_isInternalSkeletonSwitch) return;
                if (rbMale.Checked)
                {
                    string maleRef = Path.Combine(_basePath, "Humans", "H_Male_Lod2.grn");
                    if (!File.Exists(maleRef)) maleRef = Path.Combine(Granny3DControl.BasePath, "Humans", "H_Male_Lod2.grn");
                    if (_hasImportedRig)
                    {
                        SetGhostTargetSkeleton(maleRef, "Homme (H_Male)");
                    }
                    else
                    {
                        lblSkeletonName.Text = Localization.Tr("rig_lbl_skel_male", "Squelette actif : Homme (H_Male_Lod2.grn)");
                        OnSkeletonChanged(false);
                    }
                }
            };
            rbFemale.CheckedChanged += (s, e) =>
            {
                if (_isInternalSkeletonSwitch) return;
                if (rbFemale.Checked)
                {
                    string femaleRef = Path.Combine(_basePath, "Humans", "H_Female_Lod2.grn");
                    if (!File.Exists(femaleRef)) femaleRef = Path.Combine(Granny3DControl.BasePath, "Humans", "H_Female_Lod2.grn");
                    if (_hasImportedRig)
                    {
                        SetGhostTargetSkeleton(femaleRef, "Femme (H_Female)");
                    }
                    else
                    {
                        lblSkeletonName.Text = Localization.Tr("rig_lbl_skel_female", "Squelette actif : Femme (H_Female_Lod2.grn)");
                        OnSkeletonChanged(true);
                    }
                }
            };
            rbCustom.CheckedChanged += (s, e) =>
            {
                if (_isInternalSkeletonSwitch) return;
                if (rbCustom.Checked)
                {
                    if (string.IsNullOrEmpty(_customSkeletonPath) || !File.Exists(_customSkeletonPath))
                        ChooseCustomSkeleton();
                    else
                    {
                        if (_hasImportedRig)
                            SetGhostTargetSkeleton(_customSkeletonPath, _customSkeletonName);
                        else
                            OnSkeletonChangedCreature(_customSkeletonPath, _customSkeletonName);
                    }
                }
            };
            btnChooseSkeleton.Click += (s, e) => ChooseCustomSkeleton();

            chkSymmetry = new CheckBox
            {
                Text = Localization.Tr("rig_chk_symmetry", "Symétrie X automatique (déplacer G met à jour D)"),
                Checked = true,
                Location = new Point(15, 75),
                AutoSize = true,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            chkForceAutoSkin = new CheckBox
            {
                Text = Localization.Tr("rig_chk_force_skin", "Forcer le skinning volumétrique UO (recommandé si modèle statique)"),
                Checked = false,
                Location = new Point(15, 101),
                AutoSize = true,
                ForeColor = Color.LightYellow,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            chkShowGhostSkeleton = new CheckBox
            {
                Text = Localization.Tr("rig_grp_ghost", "👻 Squelette Cible Fantôme (Morphing/Aimantation)"),
                Checked = true,
                Location = new Point(15, 126),
                AutoSize = true,
                ForeColor = Color.PaleTurquoise,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            chkShowGhostSkeleton.CheckedChanged += (s, e) =>
            {
                _showGhostSkeleton = chkShowGhostSkeleton.Checked;
                glControl.Invalidate();
            };

            grpSkeleton.Controls.Add(rbMale);
            grpSkeleton.Controls.Add(rbFemale);
            grpSkeleton.Controls.Add(rbCustom);
            grpSkeleton.Controls.Add(btnChooseSkeleton);
            grpSkeleton.Controls.Add(btnReplaceWithTargetSkel);
            grpSkeleton.Controls.Add(lblSkeletonName);
            grpSkeleton.Controls.Add(chkSymmetry);
            grpSkeleton.Controls.Add(chkForceAutoSkin);
            grpSkeleton.Controls.Add(chkShowGhostSkeleton);

            // 4. Markers Adjustments Group
            var grpMarkers = new GroupBox
            {
                Text = Localization.Tr("rig_grp_markers", "4. Positionnement des Articulations (Croix 3D)"),
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ForeColor = Color.Orange,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Padding = new Padding(10)
            };

            // Panneau Unifié Morphing & Aimantation Fantôme
            var pnlGhostMorphing = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.FromArgb(24, 32, 38),
                Padding = new Padding(6),
                Margin = new Padding(0, 0, 0, 4)
            };

            var pnlSnapButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 32,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };

            var btnSnapGhost = new Button
            {
                Text = Localization.Tr("rig_btn_snap_all", "🧲 Aimanter tout sur le squelette fantôme"),
                AutoSize = true,
                Height = 28,
                BackColor = Color.FromArgb(20, 110, 75),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnSnapGhost.FlatAppearance.BorderColor = Color.FromArgb(40, 160, 100);
            btnSnapGhost.Click += (s, e) => SnapToGhostJoints(onlySelected: false);

            var btnSnapSelected = new Button
            {
                Text = Localization.Tr("rig_btn_snap_one", "🎯 Aimanter os actif"),
                AutoSize = true,
                Height = 28,
                BackColor = Color.FromArgb(40, 75, 120),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Margin = new Padding(6, 0, 0, 0)
            };
            btnSnapSelected.FlatAppearance.BorderColor = Color.FromArgb(60, 110, 170);
            btnSnapSelected.Click += (s, e) => SnapToGhostJoints(onlySelected: true);

            var btnFreezeMorphing = new Button
            {
                Text = Localization.Tr("rig_btn_freeze_deform", "💾 Figer la pose déformée"),
                AutoSize = true,
                Height = 28,
                BackColor = Color.FromArgb(90, 45, 110),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Margin = new Padding(6, 0, 0, 0)
            };
            btnFreezeMorphing.FlatAppearance.BorderColor = Color.FromArgb(120, 65, 150);
            btnFreezeMorphing.Click += (s, e) => FreezeDeformedPose();

            var btnResetPoseMorph = new Button
            {
                Text = Localization.Tr("rig_btn_orig_pose", "↩ Pose d'origine"),
                AutoSize = true,
                Height = 28,
                BackColor = Color.FromArgb(80, 45, 45),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Margin = new Padding(6, 0, 0, 0)
            };
            btnResetPoseMorph.FlatAppearance.BorderColor = Color.FromArgb(120, 60, 60);
            btnResetPoseMorph.Click += (s, e) => ResetToOriginalPose();

            pnlSnapButtons.Controls.Add(btnSnapGhost);
            pnlSnapButtons.Controls.Add(btnSnapSelected);
            pnlSnapButtons.Controls.Add(btnFreezeMorphing);
            pnlSnapButtons.Controls.Add(btnResetPoseMorph);

            var pnlMorphChecks = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 28,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0, 4, 0, 0)
            };

            chkLiveDeform = new CheckBox
            {
                Text = Localization.Tr("rig_chk_live_deform", "🔄 Déformer le maillage avec les os (Morphing en direct)"),
                Checked = false,
                AutoSize = true,
                ForeColor = Color.FromArgb(255, 215, 0),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            chkLiveDeform.CheckedChanged += (s, e) =>
            {
                _liveDeformMeshWithBones = chkLiveDeform.Checked;
                if (_liveDeformMeshWithBones)
                {
                    CaptureRestPoseSnapshot();
                    UpdateClothingAdaptationDeformation();
                }
                else
                {
                    _adaptedVertices = null;
                    _adaptedNormals = null;
                    UploadMeshToGl();
                }
                glControl.Invalidate();
            };

            chkMagnetSnap = new CheckBox
            {
                Text = Localization.Tr("rig_chk_snap_active", "🧲 Aimantation active (Snap 6cm)"),
                Checked = true,
                AutoSize = true,
                ForeColor = Color.PaleGreen,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Margin = new Padding(12, 0, 0, 0)
            };
            chkMagnetSnap.CheckedChanged += (s, e) => { _snapToTargetJoints = chkMagnetSnap.Checked; };

            chkShowGhostBody = new CheckBox
            {
                Text = Localization.Tr("rig_chk_ghost_body", "👻 Corps cible 3D (Ghost)"),
                Checked = true,
                AutoSize = true,
                ForeColor = Color.SkyBlue,
                Margin = new Padding(12, 0, 0, 0),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            chkShowGhostBody.CheckedChanged += (s, e) =>
            {
                _showGhostTargetBody = chkShowGhostBody.Checked;
                glControl.Invalidate();
            };

            pnlMorphChecks.Controls.Add(chkLiveDeform);
            pnlMorphChecks.Controls.Add(chkMagnetSnap);
            pnlMorphChecks.Controls.Add(chkShowGhostBody);

            lblAdaptTip = new Label
            {
                Text = Localization.Tr("rig_lbl_adapt_tip", "💡 Déplacez ou aimantez les os : le maillage suit en direct et s'adapte au squelette cible !"),
                Dock = DockStyle.Top,
                Height = 22,
                ForeColor = Color.LightYellow,
                Font = new Font("Segoe UI", 8F, FontStyle.Italic),
                Padding = new Padding(0, 4, 0, 0)
            };

            pnlGhostMorphing.Controls.Add(lblAdaptTip);
            pnlGhostMorphing.Controls.Add(pnlMorphChecks);
            pnlGhostMorphing.Controls.Add(pnlSnapButtons);

            var lblJointTip = new Label
            {
                Text = Localization.Tr("rig_lbl_joint_tip", "💡 Les croix 3D marquent les PIVOTS d'articulation (rotation), pas le milieu des volumes."),
                Dock = DockStyle.Top,
                Height = 20,
                ForeColor = Color.Khaki,
                Font = new Font("Segoe UI", 8F, FontStyle.Italic)
            };

            var pnlTopRigBtns = new Panel { Dock = DockStyle.Top, Height = 32 };
            var btnAutoDetect = new Button
            {
                Text = Localization.Tr("rig_btn_auto_detect", "🎯 Auto-Placement Mixamo (5 repères)"),
                Dock = DockStyle.Left,
                Width = 250,
                BackColor = Color.FromArgb(140, 70, 20),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnAutoDetect.Click += (s, e) =>
            {
                CommitPendingNudUndo();
                PushUndoState("Auto-détection repères");
                AutoPlaceMixamoLandmarks();
            };

            var btnRestoreLiveBones = new Button
            {
                Text = Localization.Tr("rig_btn_orig_skel", "🦴 Squelette d'Origine"),
                Dock = DockStyle.Right,
                Width = 230,
                BackColor = Color.FromArgb(40, 70, 110),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnRestoreLiveBones.Click += (s, e) =>
            {
                if (_liveOriginalBones != null && _liveOriginalBones.Count > 0)
                {
                    CommitPendingNudUndo();
                    PushUndoState("Restaurer squelette d'origine");
                    if (rbCustom.Checked)
                    {
                        InitializeMarkersFromCreatureBones(_liveOriginalBones);
                    }
                    else
                    {
                        InitMarkersFromLiveBones(_liveOriginalBones);
                    }
                    EnsurePreviewModel();
                    glControl.Invalidate();
                }
                else
                {
                    MessageBox.Show(Localization.Tr("rig_msg_no_orig_skel", "Aucun squelette d'origine en mémoire pour ce modèle."), "Auto-Rig Studio", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            pnlTopRigBtns.Controls.Add(btnAutoDetect);
            pnlTopRigBtns.Controls.Add(btnRestoreLiveBones);

            // Skinning Action Buttons Panel
            var pnlSkinBtns = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 4, 0, 0) };
            var btnRecalcArms = new Button
            {
                Text = Localization.Tr("rig_btn_recalc_arms", "💪 Recalculer Skinning Bras"),
                Dock = DockStyle.Left,
                Width = 250,
                BackColor = Color.FromArgb(20, 100, 80),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnRecalcArms.Click += (s, e) => { RecalculateArmSkinning(); };

            var btnRecalcAllSkin = new Button
            {
                Text = Localization.Tr("rig_btn_recalc_all", "🔥 Recalculer Tout le Skinning"),
                Dock = DockStyle.Right,
                Width = 230,
                BackColor = Color.FromArgb(90, 40, 100),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnRecalcAllSkin.Click += (s, e) => { RecalculateAllSkinning(); };

            pnlSkinBtns.Controls.Add(btnRecalcArms);
            pnlSkinBtns.Controls.Add(btnRecalcAllSkin);

            // Rig Templates (JSON) Panel
            var pnlTemplateBtns = new Panel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(0, 4, 0, 0) };
            var btnSaveTemplate = new Button
            {
                Text = Localization.Tr("rig_btn_save_template", "💾 Sauvegarder Gabarit (JSON)"),
                Dock = DockStyle.Left,
                Width = 250,
                BackColor = Color.FromArgb(60, 45, 95),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnSaveTemplate.Click += (s, e) => SaveRigTemplate();

            var btnLoadTemplate = new Button
            {
                Text = Localization.Tr("rig_btn_load_template", "📂 Charger Gabarit (JSON)"),
                Dock = DockStyle.Right,
                Width = 230,
                BackColor = Color.FromArgb(30, 80, 80),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnLoadTemplate.Click += (s, e) => LoadRigTemplate();

            pnlTemplateBtns.Controls.Add(btnSaveTemplate);
            pnlTemplateBtns.Controls.Add(btnLoadTemplate);

            // Symmetrical Mirror Buttons Panel
            var pnlMirrorBtns = new Panel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(0, 4, 0, 0) };
            var btnMirrorLtoR = new Button
            {
                Text = Localization.Tr("rig_btn_mirror_l_r", "⮂ Miroir Gauche ➔ Droite"),
                Dock = DockStyle.Left,
                Width = 250,
                BackColor = Color.FromArgb(35, 75, 60),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnMirrorLtoR.Click += (s, e) => ApplySymmetry(true);

            var btnMirrorRtoL = new Button
            {
                Text = Localization.Tr("rig_btn_mirror_r_l", "⮃ Miroir Droite ➔ Gauche"),
                Dock = DockStyle.Right,
                Width = 230,
                BackColor = Color.FromArgb(35, 60, 85),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnMirrorRtoL.Click += (s, e) => ApplySymmetry(false);

            pnlMirrorBtns.Controls.Add(btnMirrorLtoR);
            pnlMirrorBtns.Controls.Add(btnMirrorRtoL);

            var pnlJointSelRow = new Panel
            {
                Dock = DockStyle.Top,
                Height = 34,
                Padding = new Padding(0, 3, 0, 3)
            };

            var lblJoint = new Label
            {
                Text = Localization.Tr("rig_lbl_sel_cross", "Croix sélectionnée :"),
                Location = new Point(2, 6),
                AutoSize = true,
                ForeColor = Color.Gainsboro,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };
            cbJoints = new ComboBox
            {
                Location = new Point(135, 3),
                Width = 190,
                DropDownWidth = 380,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.Gainsboro,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            foreach (var m in _markers) cbJoints.Items.Add(m.DisplayName);
            cbJoints.SelectedIndex = 0;
            cbJoints.SelectedIndexChanged += (s, e) =>
            {
                CommitPendingNudUndo();
                _selectedMarkerIndex = cbJoints.SelectedIndex;
                _selectedMarkerIndices.Clear();
                if (_selectedMarkerIndex >= 0) _selectedMarkerIndices.Add(_selectedMarkerIndex);
                UpdateNudValues();
                if (chkHeatmap != null && chkHeatmap.Checked) UpdateHeatmapColors();
                UpdateBrushActiveBoneLabel();
                glControl.Invalidate();
            };

            var btnSelectAll = new Button
            {
                Text = Localization.Tr("rig_btn_all_skel", "🦴 Tout le squelette"),
                Location = new Point(330, 2),
                Size = new Size(130, 26),
                BackColor = Color.FromArgb(30, 80, 130),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold)
            };
            btnSelectAll.FlatAppearance.BorderColor = Color.FromArgb(50, 110, 170);
            btnSelectAll.Click += (s, e) => SelectAllMarkers();

            var btnDeselectAll = new Button
            {
                Text = Localization.Tr("rig_btn_none_skel", "◻ Aucun"),
                Location = new Point(466, 2),
                Size = new Size(70, 26),
                BackColor = Color.FromArgb(45, 45, 50),
                ForeColor = Color.Gainsboro,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Regular)
            };
            btnDeselectAll.FlatAppearance.BorderColor = Color.FromArgb(65, 65, 70);
            btnDeselectAll.Click += (s, e) => DeselectAllMarkers();

            pnlJointSelRow.Controls.Add(lblJoint);
            pnlJointSelRow.Controls.Add(cbJoints);
            pnlJointSelRow.Controls.Add(btnSelectAll);
            pnlJointSelRow.Controls.Add(btnDeselectAll);

            var pnlCoords = new Panel
            {
                Dock = DockStyle.Top,
                Height = 34,
                Padding = new Padding(0, 2, 0, 2),
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };
            Label CreateLbl(string txt, int x) => new Label { Text = txt, Location = new Point(x, 8), AutoSize = true, ForeColor = Color.Gainsboro };

            nudX = new NumericUpDown { DecimalPlaces = 3, Minimum = -10, Maximum = 10, Increment = 0.01m, Location = new Point(25, 6), Width = 85, BackColor = Color.FromArgb(22, 22, 24), ForeColor = Color.Gainsboro };
            nudY = new NumericUpDown { DecimalPlaces = 3, Minimum = -10, Maximum = 10, Increment = 0.01m, Location = new Point(140, 6), Width = 85, BackColor = Color.FromArgb(22, 22, 24), ForeColor = Color.Gainsboro };
            nudZ = new NumericUpDown { DecimalPlaces = 3, Minimum = -10, Maximum = 10, Increment = 0.01m, Location = new Point(255, 6), Width = 85, BackColor = Color.FromArgb(22, 22, 24), ForeColor = Color.Gainsboro };

            nudX.ValueChanged += (s, e) => OnNudChanged();
            nudY.ValueChanged += (s, e) => OnNudChanged();
            nudZ.ValueChanged += (s, e) => OnNudChanged();
            nudX.Leave += (s, e) => CommitPendingNudUndo();
            nudY.Leave += (s, e) => CommitPendingNudUndo();
            nudZ.Leave += (s, e) => CommitPendingNudUndo();

            pnlCoords.Controls.Add(CreateLbl("X:", 5));
            pnlCoords.Controls.Add(nudX);
            pnlCoords.Controls.Add(CreateLbl("Y:", 120));
            pnlCoords.Controls.Add(nudY);
            pnlCoords.Controls.Add(CreateLbl("Z:", 235));
            pnlCoords.Controls.Add(nudZ);

            // Rotation Controls Panel
            pnlRotControls = new Panel
            {
                Dock = DockStyle.Top,
                Height = 32,
                Padding = new Padding(0, 2, 0, 2),
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };
            nudRoll = new NumericUpDown { DecimalPlaces = 1, Minimum = -180, Maximum = 180, Increment = 5m, Location = new Point(115, 4), Width = 75, BackColor = Color.FromArgb(22, 22, 24), ForeColor = Color.Gold };
            nudPitch = new NumericUpDown { DecimalPlaces = 1, Minimum = -90, Maximum = 90, Increment = 5m, Location = new Point(245, 4), Width = 70, BackColor = Color.FromArgb(22, 22, 24), ForeColor = Color.Gainsboro };
            nudYaw = new NumericUpDown { DecimalPlaces = 1, Minimum = -90, Maximum = 90, Increment = 5m, Location = new Point(365, 4), Width = 70, BackColor = Color.FromArgb(22, 22, 24), ForeColor = Color.Gainsboro };

            nudRoll.ValueChanged += (s, e) => OnNudRotChanged();
            nudPitch.ValueChanged += (s, e) => OnNudRotChanged();
            nudYaw.ValueChanged += (s, e) => OnNudRotChanged();
            nudRoll.Leave += (s, e) => CommitPendingNudUndo();
            nudPitch.Leave += (s, e) => CommitPendingNudUndo();
            nudYaw.Leave += (s, e) => CommitPendingNudUndo();

            pnlRotControls.Controls.Add(CreateLbl(Localization.Tr("rig_lbl_twist", "Torsion (Roll) :"), 5));
            pnlRotControls.Controls.Add(nudRoll);
            pnlRotControls.Controls.Add(CreateLbl("Pitch :", 195));
            pnlRotControls.Controls.Add(nudPitch);
            pnlRotControls.Controls.Add(CreateLbl("Yaw :", 325));
            pnlRotControls.Controls.Add(nudYaw);

            // Quick Rotation Presets Panel
            pnlRotBtns = new Panel
            {
                Dock = DockStyle.Top,
                Height = 30,
                Padding = new Padding(0, 2, 0, 2)
            };
            Button CreateRotBtn(string text, int x, int width, Action act)
            {
                var b = new Button
                {
                    Text = text,
                    Location = new Point(x, 1),
                    Size = new Size(width, 25),
                    BackColor = Color.FromArgb(45, 45, 48),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 8F, FontStyle.Regular)
                };
                b.FlatAppearance.BorderColor = Color.FromArgb(65, 65, 70);
                b.Click += (s, e) => { act(); };
                return b;
            }

            pnlRotBtns.Controls.Add(CreateRotBtn("⟲ -15°", 5, 55, () => ApplyRollOffset(-15f)));
            pnlRotBtns.Controls.Add(CreateRotBtn("⟳ +15°", 65, 55, () => ApplyRollOffset(15f)));
            pnlRotBtns.Controls.Add(CreateRotBtn(Localization.Tr("rig_palm_down", "Paume Bas (90°)"), 125, 115, () => SetRollExact(90f)));
            pnlRotBtns.Controls.Add(CreateRotBtn(Localization.Tr("rig_palm_back", "Paume Arr. (180°)"), 245, 125, () => SetRollExact(180f)));
            pnlRotBtns.Controls.Add(CreateRotBtn(Localization.Tr("rig_palm_default", "0° (Défaut)"), 375, 80, () => SetRollExact(0f)));

            var pnlArmTPose = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 32,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0),
                Padding = new Padding(0, 2, 0, 2)
            };

            var btnAlignArmsTPose = new Button
            {
                Text = Localization.Tr("rig_btn_align_tpose", "🤸 Aligner les Bras en T-Pose (Bipèdes / Humanoïdes)"),
                Size = new Size(360, 26),
                BackColor = Color.FromArgb(40, 80, 130),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 2, 2, 0),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnAlignArmsTPose.FlatAppearance.BorderColor = Color.FromArgb(60, 100, 150);
            btnAlignArmsTPose.Click += (s, e) => AlignArmsToHorizontalTPose();
            pnlArmTPose.Controls.Add(btnAlignArmsTPose);

            lblRotTip = new Label
            {
                Text = Localization.Tr("rig_lbl_rot_tip", "💡 Ctrl + glisser = multi-sélection. Les boutons d'échelle agissent sur la sélection (ou tout le squelette)."),
                Dock = DockStyle.Top,
                Height = 22,
                Padding = new Padding(0, 4, 0, 0),
                AutoSize = false,
                ForeColor = Color.Orange,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold)
            };

            var btnResetPose = new Button
            {
                Text = Localization.Tr("rig_btn_reset_pose", "🔄 Réinitialiser les repères Biped UO par défaut"),
                Dock = DockStyle.Top,
                Height = 28,
                BackColor = Color.FromArgb(45, 45, 48),
                ForeColor = Color.Gainsboro,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                Margin = new Padding(0, 4, 0, 0)
            };
            btnResetPose.Click += (s, e) =>
            {
                CommitPendingNudUndo();
                PushUndoState("Réinitialiser repères Biped UO");
                if (rbCustom.Checked && _refBones != null && _refBones.Count > 0)
                {
                    InitializeMarkersFromCreatureBones(_refBones);
                }
                else
                {
                    InitializeDefaultMarkers();
                    if (_refBones != null && _refBones.Count > 0)
                    {
                        InitMarkersFromLiveBones(_refBones);
                    }
                }
                UpdateNudValues();
                EnsurePreviewModel();
                glControl.Invalidate();
            };

            void AddRowToMarkers(Control c)
            {
                grpMarkers.Controls.Add(c);
                c.SendToBack();
            }

            AddRowToMarkers(pnlGhostMorphing);
            AddRowToMarkers(lblJointTip);
            AddRowToMarkers(pnlTopRigBtns);
            AddRowToMarkers(pnlSkinBtns);
            AddRowToMarkers(pnlTemplateBtns);
            AddRowToMarkers(pnlMirrorBtns);
            AddRowToMarkers(pnlJointSelRow);
            AddRowToMarkers(pnlCoords);
            AddRowToMarkers(pnlRotControls);
            AddRowToMarkers(pnlRotBtns);
                        AddRowToMarkers(pnlArmTPose);
            AddRowToMarkers(lblRotTip);
            AddRowToMarkers(btnResetPose);

            // 5. Animation Preview Group
            var grpAnim = new GroupBox
            {
                Text = Localization.Tr("rig_grp_anim", "5. Prévisualisation en Direct (Test Animation UO)"),
                Dock = DockStyle.Top,
                Height = 265,
                ForeColor = Color.MediumOrchid,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Padding = new Padding(10)
            };

            cbAnimTest = new ComboBox
            {
                Dock = DockStyle.Top,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(22, 22, 24),
                ForeColor = Color.Gainsboro,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };
            cbAnimTest.SelectedIndexChanged += (s, e) => LoadSelectedTestAnimation();

            var pnlAnimBtns = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0, 6, 0, 0) };
            btnPlayAnim = new Button
            {
                Text = Localization.Tr("rig_btn_play_anim", "▶ Lancer le Test"),
                Location = new Point(0, 4),
                Width = 145,
                Height = 28,
                BackColor = Color.FromArgb(80, 40, 110),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnPlayAnim.Click += (s, e) => TogglePlayAnimation();

            btnStopAnim = new Button
            {
                Text = Localization.Tr("rig_btn_stop_anim", "⏹ Pose Repos"),
                Location = new Point(152, 4),
                Width = 110,
                Height = 28,
                BackColor = Color.FromArgb(48, 48, 52),
                ForeColor = Color.Gainsboro,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };
            btnStopAnim.Click += (s, e) => StopAnimation();

            var btnVictoryAnim = new Button
            {
                Text = Localization.Tr("rig_btn_victory", "✨ Test Doigts (Victoire)"),
                Location = new Point(268, 4),
                Width = 200,
                Height = 28,
                BackColor = Color.FromArgb(30, 115, 80),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnVictoryAnim.Click += (s, e) =>
            {
                for (int i = 0; i < cbAnimTest.Items.Count; i++)
                {
                    string itemStr = cbAnimTest.Items[i].ToString() ?? "";
                    if (itemStr.IndexOf("Victory_01", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        itemStr.IndexOf("Victory", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cbAnimTest.SelectedIndex = i;
                        break;
                    }
                }
                if (!_isPlayingAnim) TogglePlayAnimation();
            };

            var btnImportAnim = new Button
            {
                Text = Localization.Tr("rig_btn_import_action", "📂 Importer Action..."),
                Location = new Point(474, 4),
                Width = 160,
                Height = 28,
                BackColor = Color.FromArgb(40, 80, 130),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnImportAnim.Click += (s, e) => PromptImportTestAnimation();

            pnlAnimBtns.Controls.Add(btnPlayAnim);
            pnlAnimBtns.Controls.Add(btnStopAnim);
            pnlAnimBtns.Controls.Add(btnVictoryAnim);
            pnlAnimBtns.Controls.Add(btnImportAnim);

            // Panneau Poser en T-Pose & Figer la Pose
            var pnlTPoseBtns = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0, 4, 0, 4) };
            btnPoseHumanTPose = new Button
            {
                Text = Localization.Tr("rig_btn_pose_tpose", "🧍 Poser en T-Pose Humaine"),
                Location = new Point(0, 4),
                Width = 230,
                Height = 28,
                BackColor = Color.FromArgb(35, 100, 150),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnPoseHumanTPose.Click += (s, e) => ApplyHumanTPose();

            btnFreezeAnimPose = new Button
            {
                Text = Localization.Tr("rig_btn_freeze_anim_pose", "📸 Figer la pose actuelle comme base"),
                Location = new Point(238, 4),
                Width = 270,
                Height = 28,
                BackColor = Color.FromArgb(120, 65, 150),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnFreezeAnimPose.Click += (s, e) => FreezeCurrentAnimatedPose();

            pnlTPoseBtns.Controls.Add(btnPoseHumanTPose);
            pnlTPoseBtns.Controls.Add(btnFreezeAnimPose);

            // Finger Flex Test Panel (interactive slider & quick buttons)
            var pnlFingerFlex = new Panel { Dock = DockStyle.Top, Height = 62, Padding = new Padding(0, 4, 0, 0) };
            lblFingerFlex = new Label
            {
                Text = Localization.Tr("rig_lbl_finger_flex", "✋ Test Flexion Doigts / Poing : 0%"),
                Location = new Point(0, 4),
                AutoSize = true,
                ForeColor = Color.Gold,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            var btnFlexOpen = new Button
            {
                Text = Localization.Tr("rig_btn_flex_open", "Ouvrir"),
                Location = new Point(285, 2),
                Size = new Size(60, 22),
                BackColor = Color.FromArgb(45, 45, 48),
                ForeColor = Color.Gainsboro,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Regular)
            };
            var btnFlexFist = new Button
            {
                Text = Localization.Tr("rig_btn_flex_fist", "Poing"),
                Location = new Point(350, 2),
                Size = new Size(60, 22),
                BackColor = Color.FromArgb(120, 50, 20),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold)
            };
            tbFingerFlex = new TrackBar
            {
                Location = new Point(0, 26),
                Width = 475,
                Height = 26,
                Minimum = 0,
                Maximum = 100,
                TickStyle = TickStyle.None
            };
            btnFlexOpen.Click += (s, e) =>
            {
                _isAnimTesting = true;
                tbFingerFlex.Value = 0;
                _fingerFlexAmount = 0f;
                lblFingerFlex.Text = Localization.Tr("rig_lbl_finger_flex", "✋ Test Flexion Doigts / Poing : 0%");
                ApplyAnimationPose(_animTime);
                glControl.Invalidate();
            };
            btnFlexFist.Click += (s, e) =>
            {
                _isAnimTesting = true;
                tbFingerFlex.Value = 100;
                _fingerFlexAmount = 1.0f;
                lblFingerFlex.Text = Localization.TrFmt("rig_lbl_finger_flex_pct", "✋ Test Flexion Doigts / Poing : {0}%", 100);
                ApplyAnimationPose(_animTime);
                glControl.Invalidate();
            };
            tbFingerFlex.Scroll += (s, e) =>
            {
                _isAnimTesting = true;
                _fingerFlexAmount = tbFingerFlex.Value / 100f;
                lblFingerFlex.Text = Localization.TrFmt("rig_lbl_finger_flex_pct", "✋ Test Flexion Doigts / Poing : {0}%", tbFingerFlex.Value);
                ApplyAnimationPose(_animTime);
                glControl.Invalidate();
            };
            pnlFingerFlex.Controls.Add(lblFingerFlex);
            pnlFingerFlex.Controls.Add(btnFlexOpen);
            pnlFingerFlex.Controls.Add(btnFlexFist);
            pnlFingerFlex.Controls.Add(tbFingerFlex);

            tbAnimScrub = new TrackBar
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                Minimum = 0,
                Maximum = 1000,
                TickStyle = TickStyle.None
            };
            tbAnimScrub.Scroll += (s, e) =>
            {
                if (_testAnim != null)
                {
                    _isAnimTesting = true;
                    if (!_isPlayingAnim && btnPlayAnim != null) btnPlayAnim.Text = "▶ Reprendre";
                    _animTime = (tbAnimScrub.Value / 1000f) * _testAnim.Duration;
                    ApplyAnimationPose(_animTime);
                    glControl.Invalidate();
                }
            };

            grpAnim.Controls.Add(tbAnimScrub);
            grpAnim.Controls.Add(pnlFingerFlex);
            grpAnim.Controls.Add(pnlTPoseBtns);
            grpAnim.Controls.Add(pnlAnimBtns);
            grpAnim.Controls.Add(cbAnimTest);

            // 6. Validation Action Group
            var grpAction = new GroupBox
            {
                Text = Localization.Tr("rig_grp_action", "6. Enregistrement"),
                Dock = DockStyle.Top,
                Height = 90,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Padding = new Padding(10)
            };

            btnValidate = new Button
            {
                Text = Localization.Tr("rig_btn_validate", "⚡ Valider & Générer le Character UO (.char)"),
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(24, 120, 56),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold)
            };
            btnValidate.Click += (s, e) => GenerateAndSaveCharacter();

            grpAction.Controls.Add(btnValidate);

            // Add all groups in order (Dock=Top stacks from bottom up or top down depending on add order)
            pnlSidebar.Controls.Add(grpAction);
            pnlSidebar.Controls.Add(grpAnim);
            pnlSidebar.Controls.Add(grpMarkers);
            pnlSidebar.Controls.Add(grpSkeleton);
            pnlSidebar.Controls.Add(grpTransform);
            pnlSidebar.Controls.Add(grpSource);

            // Reorder panels from top to bottom
            grpSource.BringToFront();
            grpTransform.BringToFront();
            grpSkeleton.BringToFront();
            grpMarkers.BringToFront();
            grpAnim.BringToFront();
            grpAction.BringToFront();

            split.Panel2.Controls.Add(pnlSidebar);
            Controls.Add(split);

            Shown += (s, e) =>
            {
                try
                {
                    split.Panel1MinSize = 250;
                    split.Panel2MinSize = 380;

                    int rightPanelDesiredWidth = 540;
                    int calculatedDist = split.Width - rightPanelDesiredWidth;
                    int maxDist = split.Width - split.Panel2MinSize - 10;
                    int minDist = split.Panel1MinSize;

                    if (calculatedDist > maxDist) calculatedDist = maxDist;
                    if (calculatedDist < minDist) calculatedDist = minDist;

                    if (calculatedDist >= split.Panel1MinSize && calculatedDist <= split.Width - split.Panel2MinSize)
                    {
                        split.SplitterDistance = calculatedDist;
                    }
                }
                catch { }

                glControl.Invalidate();
            };

            FormClosing += (s, e) =>
            {
                _nudDebounceTimer?.Stop();
                _nudDebounceTimer?.Dispose();
                _animTimer?.Stop();
                CleanupGlResources();
            };
        }

        // ==========================================
        // UNDO / REDO MANAGEMENT
        // ==========================================
        private RigUndoState CaptureCurrentState(string actionName = "")
        {
            var state = new RigUndoState
            {
                ActionName = actionName,
                SelectedIndex = _selectedMarkerIndex,
                SelectedIndices = new List<int>(_selectedMarkerIndices),
                Scale = _scale,
                RotX = _rotX,
                RotY = _rotY,
                RotZ = _rotZ,
                MirrorX = _mirrorX,
                Offset = _offset,
                RefPath = _refPath ?? string.Empty,
                CustomSkeletonPath = _customSkeletonPath ?? string.Empty,
                CustomSkeletonName = _customSkeletonName ?? string.Empty,
                IsMale = rbMale != null && rbMale.Checked,
                IsFemale = rbFemale != null && rbFemale.Checked,
                IsCustom = rbCustom != null && rbCustom.Checked,
                Markers = new List<RigUndoState.MarkerState>(_markers.Count)
            };

            foreach (var m in _markers)
            {
                state.Markers.Add(new RigUndoState.MarkerState
                {
                    BoneName = m.BoneName,
                    DisplayName = m.DisplayName,
                    Position = m.Position,
                    RotationDegrees = m.RotationDegrees,
                    Color = m.Color,
                    ParentName = m.ParentName,
                    SymmetricBoneName = m.SymmetricBoneName
                });
            }

            if (_rawSkin != null)
            {
                state.RawSkin = new VertexInfluence[_rawSkin.Length][];
                for (int i = 0; i < _rawSkin.Length; i++)
                {
                    if (_rawSkin[i] != null)
                    {
                        state.RawSkin[i] = new VertexInfluence[_rawSkin[i].Length];
                        Array.Copy(_rawSkin[i], state.RawSkin[i], _rawSkin[i].Length);
                    }
                }
            }

            return state;
        }

        public void PushUndoState(string actionName = "")
        {
            if (_isApplyingUndoRedo) return;
            _undoList.Add(CaptureCurrentState(actionName));
            if (_undoList.Count > MaxUndoSteps)
            {
                _undoList.RemoveAt(0);
            }
            _redoList.Clear();
            UpdateUndoRedoButtons();
        }

        private void CommitPendingNudUndo()
        {
            if (_nudPendingUndoState != null)
            {
                _nudDebounceTimer?.Stop();
                _undoList.Add(_nudPendingUndoState);
                if (_undoList.Count > MaxUndoSteps) _undoList.RemoveAt(0);
                _redoList.Clear();
                _nudPendingUndoState = null;
                UpdateUndoRedoButtons();
            }
        }

        private void RecordNudChange()
        {
            if (_isUpdatingNud || _isApplyingUndoRedo) return;
            if (_nudPendingUndoState == null)
            {
                _nudPendingUndoState = CaptureCurrentState("Modification numérique");
            }
            if (_nudDebounceTimer == null)
            {
                _nudDebounceTimer = new System.Windows.Forms.Timer { Interval = 450 };
                _nudDebounceTimer.Tick += (s, e) =>
                {
                    _nudDebounceTimer.Stop();
                    CommitPendingNudUndo();
                };
            }
            else
            {
                _nudDebounceTimer.Stop();
            }
            _nudDebounceTimer.Start();
        }

        public void PerformUndo()
        {
            CommitPendingNudUndo();
            if (_undoList.Count == 0) return;

            var currentState = CaptureCurrentState("RedoState");
            _redoList.Add(currentState);

            int lastIdx = _undoList.Count - 1;
            var targetState = _undoList[lastIdx];
            _undoList.RemoveAt(lastIdx);

            ApplyState(targetState);
            UpdateUndoRedoButtons();
        }

        public void PerformRedo()
        {
            CommitPendingNudUndo();
            if (_redoList.Count == 0) return;

            var currentState = CaptureCurrentState("UndoState");
            _undoList.Add(currentState);

            int lastIdx = _redoList.Count - 1;
            var targetState = _redoList[lastIdx];
            _redoList.RemoveAt(lastIdx);

            ApplyState(targetState);
            UpdateUndoRedoButtons();
        }

        private void ApplyState(RigUndoState state)
        {
            _isApplyingUndoRedo = true;
            try
            {
                // 1. Modèle transform
                bool modelTransformChanged = (_scale != state.Scale || _rotX != state.RotX || _rotY != state.RotY || _rotZ != state.RotZ || _mirrorX != state.MirrorX || _offset != state.Offset);
                _scale = state.Scale;
                _rotX = state.RotX;
                _rotY = state.RotY;
                _rotZ = state.RotZ;
                _mirrorX = state.MirrorX;
                _offset = state.Offset;
                if (nudScale != null)
                {
                    _isInternalScaleChange = true;
                    nudScale.Value = (decimal)MathHelper.Clamp(_scale, (float)nudScale.Minimum, (float)nudScale.Maximum);
                    _isInternalScaleChange = false;
                }

                if (modelTransformChanged)
                {
                    RebakeModelTransform();
                }

                // 2. Squelette de référence si changé
                if (!string.IsNullOrEmpty(state.RefPath) && !string.Equals(_refPath, state.RefPath, StringComparison.OrdinalIgnoreCase))
                {
                    _refPath = state.RefPath;
                    _customSkeletonPath = state.CustomSkeletonPath;
                    _customSkeletonName = state.CustomSkeletonName;
                    _isInternalSkeletonSwitch = true;
                    try
                    {
                        if (rbMale != null) rbMale.Checked = state.IsMale;
                        if (rbFemale != null) rbFemale.Checked = state.IsFemale;
                        if (rbCustom != null) rbCustom.Checked = state.IsCustom;
                        if (lblSkeletonName != null)
                        {
                            if (state.IsMale) lblSkeletonName.Text = "Squelette actif : Homme (H_Male_Lod2.grn)";
                            else if (state.IsFemale) lblSkeletonName.Text = "Squelette actif : Femme (H_Female_Lod2.grn)";
                            else lblSkeletonName.Text = $"Squelette actif : {_customSkeletonName} ({Path.GetFileName(_customSkeletonPath)})";
                        }
                    }
                    finally
                    {
                        _isInternalSkeletonSwitch = false;
                    }
                    LoadReferenceBones();
                    PopulateTestAnimations();
                }

                // 3. Markers
                _markers.Clear();
                foreach (var ms in state.Markers)
                {
                    _markers.Add(new JointMarker
                    {
                        BoneName = ms.BoneName,
                        DisplayName = ms.DisplayName,
                        Position = ms.Position,
                        RotationDegrees = ms.RotationDegrees,
                        Color = ms.Color,
                        ParentName = ms.ParentName,
                        SymmetricBoneName = ms.SymmetricBoneName
                    });
                }

                cbJoints.BeginUpdate();
                cbJoints.Items.Clear();
                foreach (var m in _markers) cbJoints.Items.Add(m.DisplayName);
                cbJoints.EndUpdate();

                // 4. Sélections
                _selectedMarkerIndex = (state.SelectedIndex >= 0 && state.SelectedIndex < _markers.Count) ? state.SelectedIndex : -1;
                _selectedMarkerIndices.Clear();
                foreach (int idx in state.SelectedIndices)
                {
                    if (idx >= 0 && idx < _markers.Count)
                        _selectedMarkerIndices.Add(idx);
                }

                if (_selectedMarkerIndex >= 0 && _selectedMarkerIndex < cbJoints.Items.Count)
                {
                    cbJoints.SelectedIndex = _selectedMarkerIndex;
                }
                else if (cbJoints.Items.Count > 0)
                {
                    cbJoints.SelectedIndex = 0;
                    _selectedMarkerIndex = 0;
                    _selectedMarkerIndices.Add(0);
                }

                if (state.RawSkin != null)
                {
                    _rawSkin = new VertexInfluence[state.RawSkin.Length][];
                    for (int i = 0; i < state.RawSkin.Length; i++)
                    {
                        if (state.RawSkin[i] != null)
                        {
                            _rawSkin[i] = new VertexInfluence[state.RawSkin[i].Length];
                            Array.Copy(state.RawSkin[i], _rawSkin[i], state.RawSkin[i].Length);
                        }
                    }
                    if (_previewModel != null && _previewModel.Parts.Count > 0)
                    {
                        _previewModel.Parts[0].Skin = _rawSkin;
                    }
                    if (chkHeatmap != null && chkHeatmap.Checked) UpdateHeatmapColors();
                    if (_isClothingAdaptMode) UpdateClothingAdaptationDeformation();
                }

                UpdateNudValues();
                EnsurePreviewModel();
                RefreshAnimatedPoseIfTesting();
                glControl.Invalidate();
            }
            finally
            {
                _isApplyingUndoRedo = false;
            }
        }

        private void UpdateUndoRedoButtons()
        {
            if (btnUndo != null)
            {
                btnUndo.Enabled = _undoList.Count > 0;
                btnUndo.BackColor = btnUndo.Enabled ? Color.FromArgb(30, 80, 140) : Color.FromArgb(40, 42, 46);
                btnUndo.ForeColor = btnUndo.Enabled ? Color.White : Color.FromArgb(120, 120, 125);
                btnUndo.FlatAppearance.BorderColor = btnUndo.Enabled ? Color.FromArgb(60, 120, 200) : Color.FromArgb(60, 60, 65);
                string last = _undoList.Count > 0 ? _undoList[^1].ActionName : "";
                btnUndo.Text = string.IsNullOrEmpty(last) ? "↩ Annuler (Ctrl+Z)" : $"↩ Annuler: {last} (Ctrl+Z)";
            }
            if (btnRedo != null)
            {
                btnRedo.Enabled = _redoList.Count > 0;
                btnRedo.BackColor = btnRedo.Enabled ? Color.FromArgb(30, 80, 140) : Color.FromArgb(40, 42, 46);
                btnRedo.ForeColor = btnRedo.Enabled ? Color.White : Color.FromArgb(120, 120, 125);
                btnRedo.FlatAppearance.BorderColor = btnRedo.Enabled ? Color.FromArgb(60, 120, 200) : Color.FromArgb(60, 60, 65);
                string next = _redoList.Count > 0 ? _redoList[^1].ActionName : "";
                btnRedo.Text = string.IsNullOrEmpty(next) ? "↪ Rétablir (Ctrl+Y)" : $"↪ Rétablir: {next} (Ctrl+Y)";
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Z))
            {
                PerformUndo();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z))
            {
                PerformRedo();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void NudgeOffset(float dx, float dy, float dz)
        {
            CommitPendingNudUndo();
            PushUndoState("Décalage modèle");

            var delta = new Vector3(dx, dy, dz);
            _offset += delta;
            foreach (var m in _markers)
            {
                m.Position += delta;
            }
            RebakeModelTransform();
            UpdateNudValues();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void RotateModel(float dx, float dy, float dz)
        {
            CommitPendingNudUndo();
            PushUndoState("Rotation modèle");

            _rotX = (_rotX + dx) % 360f;
            _rotY = (_rotY + dy) % 360f;
            _rotZ = (_rotZ + dz) % 360f;
            RebakeModelTransform();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void ToggleMirrorX()
        {
            CommitPendingNudUndo();
            PushUndoState("Miroir X modèle");

            _mirrorX = !_mirrorX;
            RebakeModelTransform();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void AutoStandUp()
        {
            if (_baseVertices == null || _baseVertices.Length == 0) return;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            foreach (var v in _baseVertices)
            {
                minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
                minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);
            }

            float spanX = maxX - minX;
            float spanY = maxY - minY;
            float spanZ = maxZ - minZ;

            // If depth (Y) is much larger than height (Z), model is lying face-down or on back along Y -> rotate 90 deg around X
            if (spanY > spanZ * 1.1f)
            {
                RotateModel(90f, 0, 0);
            }
            // If width (X) is much larger than height (Z), model is lying along X -> rotate 90 deg around Y
            else if (spanX > spanZ * 1.3f)
            {
                RotateModel(0, 90f, 0);
            }
            else
            {
                // Toggle rotation 90 deg around X
                RotateModel(90f, 0, 0);
            }
            AutoCenterAndGround();
        }

        private void AutoCenterAndGround()
        {
            if (_baseVertices == null || _baseVertices.Length == 0) return;
            CommitPendingNudUndo();
            PushUndoState("Centrer et poser modèle au sol");

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            foreach (var v in _baseVertices)
            {
                minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
                minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);
            }

            float centerX = (minX + maxX) * 0.5f;
            float centerY = (minY + maxY) * 0.5f;

            var shift = new Vector3(-centerX, -centerY, -minZ);
            _offset += shift;
            foreach (var m in _markers)
            {
                m.Position += shift;
            }

            RebakeModelTransform();
            UpdateNudValues();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void AutoScaleToSkeleton()
        {
            if (_baseVertices == null || _baseVertices.Length == 0) return;
            CommitPendingNudUndo();
            PushUndoState("Ajuster modèle au squelette");

            float minZ = float.MaxValue, maxZ = float.MinValue;
            float minXs = float.MaxValue, maxXs = float.MinValue, minYs = float.MaxValue, maxYs = float.MinValue;
            foreach (var v in _baseVertices)
            {
                minZ = Math.Min(minZ, v.Z);
                maxZ = Math.Max(maxZ, v.Z);
                minXs = Math.Min(minXs, v.X); maxXs = Math.Max(maxXs, v.X);
                minYs = Math.Min(minYs, v.Y); maxYs = Math.Max(maxYs, v.Y);
            }

            float currentH = maxZ - minZ;
            // Modèle probablement couché : utiliser la plus grande dimension.
            float otherMax = Math.Max(maxXs - minXs, maxYs - minYs);
            if (currentH < otherMax * 0.05f) currentH = otherMax;
            if (currentH > 1e-4f)
            {
                float targetH = 1.75f; // Standard UO Biped humanoid height
                if (rbCustom != null && rbCustom.Checked && _refBones != null && _refBones.Count > 0)
                {
                    float refMinZ = float.MaxValue, refMaxZ = float.MinValue;
                    foreach (var b in _refBones)
                    {
                        if (Math.Abs(b.InverseBindMatrix.Determinant) > 1e-5f)
                        {
                            float bz = Matrix4.Invert(b.InverseBindMatrix).Row3.Z;
                            refMinZ = Math.Min(refMinZ, bz);
                            refMaxZ = Math.Max(refMaxZ, bz);
                        }
                    }
                    if (refMaxZ > refMinZ + 0.1f)
                    {
                        targetH = (refMaxZ - refMinZ) * 1.1f;
                    }
                }

                float factor = targetH / currentH;
                SetModelScale(_scale * factor);
                AutoCenterAndGround();
            }
        }

        private void SetModelScale(float newScale)
        {
            newScale = MathHelper.Clamp(newScale, 0.0001f, 1000000f);
            _scale = newScale;
            if (nudScale != null)
            {
                _isInternalScaleChange = true;
                nudScale.Value = (decimal)_scale;
                _isInternalScaleChange = false;
            }
            RebakeModelTransform();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void OnMeshScaleChanged()
        {
            if (_isInternalScaleChange || nudScale == null || _isApplyingUndoRedo) return;
            RecordNudChange();
            _scale = (float)nudScale.Value;
            RebakeModelTransform();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void SetTransformTarget(RigTransformTarget target)
        {
            _currentTransformTarget = target;
            UpdateTransformTargetUI();
        }

        private void UpdateTransformTargetUI()
        {
            if (btnTargetMesh == null || btnTargetSkeleton == null || btnTargetBoth == null) return;

            void StyleBtn(Button btn, bool active, Color activeColor)
            {
                btn.BackColor = active ? activeColor : Color.FromArgb(40, 42, 46);
                btn.ForeColor = active ? Color.White : Color.Gainsboro;
                btn.FlatAppearance.BorderColor = active ? Color.FromArgb(100, 200, 255) : Color.FromArgb(65, 65, 70);
                btn.FlatAppearance.BorderSize = active ? 2 : 1;
            }

            StyleBtn(btnTargetMesh, _currentTransformTarget == RigTransformTarget.Mesh, Color.FromArgb(20, 100, 160));
            StyleBtn(btnTargetSkeleton, _currentTransformTarget == RigTransformTarget.Skeleton, Color.FromArgb(30, 120, 80));
            StyleBtn(btnTargetBoth, _currentTransformTarget == RigTransformTarget.Both, Color.FromArgb(110, 50, 140));

            string targetName = _currentTransformTarget == RigTransformTarget.Mesh ? "Modèle" :
                                _currentTransformTarget == RigTransformTarget.Skeleton ? "Squelette" : "Modèle + Squelette";
            if (lblNudge != null) lblNudge.Text = $"Position ({targetName}) :";
            if (lblScale != null) lblScale.Text = $"Échelle ({targetName}) :";
        }

        private void RotateTarget(float rx, float ry, float rz)
        {
            if (_currentTransformTarget == RigTransformTarget.Mesh)
            {
                RotateModel(rx, ry, rz);
            }
            else if (_currentTransformTarget == RigTransformTarget.Skeleton)
            {
                RotateSkeletonMarkers(rx, ry, rz, pivotAroundModel: false);
            }
            else // Both
            {
                RotateModel(rx, ry, rz);
                RotateSkeletonMarkers(rx, ry, rz, pivotAroundModel: true);
            }
        }

        private void RotateSkeletonMarkers(float rx, float ry, float rz, bool pivotAroundModel = false)
        {
            if (_markers == null || _markers.Count == 0) return;
            CommitPendingNudUndo();
            PushUndoState($"Rotation squelette ({rx:0}°, {ry:0}°, {rz:0}°)");

            List<JointMarker> targets;
            if (!pivotAroundModel && _selectedMarkerIndices.Count > 1 && _selectedMarkerIndices.Count < _markers.Count)
                targets = _selectedMarkerIndices.Where(i => i >= 0 && i < _markers.Count).Select(i => _markers[i]).ToList();
            else
                targets = _markers;

            if (targets.Count == 0) return;

            Vector3 pivot;
            if (pivotAroundModel)
            {
                pivot = _offset;
            }
            else
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var m in targets)
                {
                    minX = Math.Min(minX, m.Position.X); maxX = Math.Max(maxX, m.Position.X);
                    minY = Math.Min(minY, m.Position.Y); maxY = Math.Max(maxY, m.Position.Y);
                    minZ = Math.Min(minZ, m.Position.Z); maxZ = Math.Max(maxZ, m.Position.Z);
                }
                pivot = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
            }

            var rotMat = Matrix4.CreateRotationX(MathHelper.DegreesToRadians(rx)) *
                         Matrix4.CreateRotationY(MathHelper.DegreesToRadians(ry)) *
                         Matrix4.CreateRotationZ(MathHelper.DegreesToRadians(rz));

            foreach (var m in targets)
            {
                Vector3 rel = m.Position - pivot;
                m.Position = pivot + Vector3.TransformVector(rel, rotMat);
                m.RotationDegrees = new Vector3((m.RotationDegrees.X + rx) % 360f, (m.RotationDegrees.Y + ry) % 360f, (m.RotationDegrees.Z + rz) % 360f);
            }

            UpdateNudValues();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void NudgeTarget(float dx, float dy, float dz)
        {
            var delta = new Vector3(dx, dy, dz);
            CommitPendingNudUndo();

            if (_currentTransformTarget == RigTransformTarget.Mesh)
            {
                PushUndoState("Décalage modèle");
                _offset += delta;
                RebakeModelTransform();
            }
            else if (_currentTransformTarget == RigTransformTarget.Skeleton)
            {
                PushUndoState("Décalage squelette");
                List<JointMarker> targets;
                if (_selectedMarkerIndices.Count > 0 && _selectedMarkerIndices.Count < _markers.Count)
                    targets = _selectedMarkerIndices.Where(i => i >= 0 && i < _markers.Count).Select(i => _markers[i]).ToList();
                else
                    targets = _markers;
                foreach (var m in targets) m.Position += delta;
                UpdateNudValues();
                EnsurePreviewModel();
            }
            else // Both
            {
                PushUndoState("Décalage modèle + squelette");
                _offset += delta;
                foreach (var m in _markers) m.Position += delta;
                RebakeModelTransform();
                UpdateNudValues();
                EnsurePreviewModel();
            }
            glControl.Invalidate();
        }

        private void ScaleTarget(float factor)
        {
            if (_currentTransformTarget == RigTransformTarget.Mesh)
            {
                SetModelScale(_scale * factor);
            }
            else if (_currentTransformTarget == RigTransformTarget.Skeleton)
            {
                ScaleSkeletonMarkers(factor, onlySelectedIfMultiple: false);
            }
            else // Both
            {
                SetModelScale(_scale * factor);
                ScaleSkeletonMarkers(factor, onlySelectedIfMultiple: false);
            }
        }

        private void ResetScaleTarget()
        {
            if (_currentTransformTarget == RigTransformTarget.Mesh)
            {
                SetModelScale(1.0f);
            }
            else if (_currentTransformTarget == RigTransformTarget.Skeleton)
            {
                AutoFitSkeletonHeightToMesh();
            }
            else // Both
            {
                SetModelScale(1.0f);
                AutoFitSkeletonHeightToMesh();
            }
        }

        private void AutoStandUpTarget()
        {
            if (_currentTransformTarget == RigTransformTarget.Mesh)
            {
                RotateModel(90f, 0, 0);
            }
            else if (_currentTransformTarget == RigTransformTarget.Skeleton)
            {
                RotateSkeletonMarkers(90f, 0, 0, pivotAroundModel: false);
            }
            else // Both
            {
                AutoStandUp();
                RotateSkeletonMarkers(90f, 0, 0, pivotAroundModel: true);
            }
        }

        private void AutoGroundAndCenterTarget()
        {
            if (_currentTransformTarget == RigTransformTarget.Mesh)
            {
                if (_baseVertices == null || _baseVertices.Length == 0) return;
                CommitPendingNudUndo();
                PushUndoState("Centrer et poser modèle au sol");
                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var v in _baseVertices)
                {
                    minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                    minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
                    minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);
                }
                float centerX = (minX + maxX) * 0.5f;
                float centerY = (minY + maxY) * 0.5f;
                _offset += new Vector3(-centerX, -centerY, -minZ);
                RebakeModelTransform();
                EnsurePreviewModel();
                glControl.Invalidate();
            }
            else if (_currentTransformTarget == RigTransformTarget.Skeleton)
            {
                if (_markers == null || _markers.Count == 0) return;
                CommitPendingNudUndo();
                PushUndoState("Centrer et poser squelette au sol");
                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var m in _markers)
                {
                    minX = Math.Min(minX, m.Position.X); maxX = Math.Max(maxX, m.Position.X);
                    minY = Math.Min(minY, m.Position.Y); maxY = Math.Max(maxY, m.Position.Y);
                    minZ = Math.Min(minZ, m.Position.Z); maxZ = Math.Max(maxZ, m.Position.Z);
                }
                float centerX = (minX + maxX) * 0.5f;
                float centerY = (minY + maxY) * 0.5f;
                var shift = new Vector3(-centerX, -centerY, -minZ);
                foreach (var m in _markers) m.Position += shift;
                UpdateNudValues();
                EnsurePreviewModel();
                if (_isClothingAdaptMode) UpdateClothingAdaptationDeformation();
                glControl.Invalidate();
            }
            else // Both
            {
                AutoCenterAndGround();
            }
        }

        private void AutoScaleTargetToSkeleton()
        {
            if (_currentTransformTarget == RigTransformTarget.Skeleton)
            {
                AutoFitSkeletonHeightToMesh();
            }
            else
            {
                AutoScaleToSkeleton();
            }
        }

        private void ToggleMirrorTarget()
        {
            if (_currentTransformTarget == RigTransformTarget.Mesh)
            {
                ToggleMirrorX();
            }
            else if (_currentTransformTarget == RigTransformTarget.Skeleton)
            {
                CommitPendingNudUndo();
                PushUndoState("Miroir X squelette");
                foreach (var m in _markers)
                {
                    m.Position = new Vector3(-m.Position.X, m.Position.Y, m.Position.Z);
                }
                UpdateNudValues();
                EnsurePreviewModel();
                glControl.Invalidate();
            }
            else // Both
            {
                ToggleMirrorX();
                foreach (var m in _markers)
                {
                    m.Position = new Vector3(-m.Position.X, m.Position.Y, m.Position.Z);
                }
                UpdateNudValues();
                EnsurePreviewModel();
                glControl.Invalidate();
            }
        }

        private static List<GrannyBone> LoadBonesFromFile(string path)
        {
            var list = new List<GrannyBone>();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return list;
            try
            {
                if (path.EndsWith(".char", StringComparison.OrdinalIgnoreCase))
                {
                    var charModel = GrannyModelFile.Load(path);
                    if (charModel?.Bones != null) list.AddRange(charModel.Bones);
                }
                else
                {
                    var parser = new GrannyFormatParser();
                    if (parser.Load(path) && parser.Bones != null) list.AddRange(parser.Bones);
                }
            }
            catch { }
            for (int i = 0; i < list.Count; i++) list[i].Id = i;
            if (list.Count >= 10)
            {
                var bw = GlbExporter.ComputeBindWorldMatrices(list);
                float spread = GlbExporter.ComputeMaleWideLegSpreadRadians(list, bw);
                if (spread > 1e-4f)
                {
                    GlbExporter.ApplyMaleWideLegSpreadToBones(list, spread, out _);
                }
            }
            return list;
        }

        private void SetGhostTargetSkeleton(string targetPath, string targetName)
        {
            if (string.IsNullOrEmpty(targetPath) || !File.Exists(targetPath)) return;

            _ghostSkeletonPath = targetPath;
            _ghostSkeletonName = !string.IsNullOrEmpty(targetName) ? targetName : Path.GetFileNameWithoutExtension(targetPath);
            _ghostRefBones = LoadBonesFromFile(targetPath);
            _customSkeletonPath = targetPath;
            _customSkeletonName = _ghostSkeletonName;
            _refPath = targetPath;
            _refBones = new List<GrannyBone>(_ghostRefBones);
            _showGhostSkeleton = true;
            if (chkShowGhostSkeleton != null) chkShowGhostSkeleton.Checked = true;

            if (_unadaptedBaseVertices == null)
            {
                CaptureRestPoseSnapshot();
            }

            _targetReferenceJointPositions.Clear();
            for (int i = 0; i < _ghostRefBones.Count; i++)
            {
                var b = _ghostRefBones[i];
                if (Math.Abs(b.InverseBindMatrix.Determinant) > 1e-5f)
                {
                    var world = Matrix4.Invert(b.InverseBindMatrix);
                    _targetReferenceJointPositions[b.Name] = world.Row3.Xyz;
                }
                else
                {
                    _targetReferenceJointPositions[b.Name] = b.LocalPosition;
                }
            }

            LoadGhostTargetBody();

            int myBonesCount = _previewModel?.Bones?.Count ?? _markers.Count;
            if (lblSkeletonName != null)
            {
                lblSkeletonName.Text = $"Rig modèle : {myBonesCount} os | Fantôme cible : {_ghostSkeletonName} ({_ghostRefBones.Count} os)";
            }

            glControl.Invalidate();
        }

        private void SnapToGhostJoints(bool onlySelected = false)
        {
            if (_targetReferenceJointPositions.Count == 0)
            {
                MessageBox.Show("Aucun squelette fantôme n'est actif. Veuillez sélectionner un squelette cible dans l'étape 3.", "Aimantation Fantôme", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            CommitPendingNudUndo();
            PushUndoState(onlySelected ? "Aimanter os sélectionné sur le fantôme" : "Aimanter tout sur le squelette fantôme");

            List<JointMarker> targets;
            if (onlySelected && _selectedMarkerIndex >= 0 && _selectedMarkerIndex < _markers.Count)
            {
                targets = new List<JointMarker> { _markers[_selectedMarkerIndex] };
            }
            else
            {
                targets = _markers;
            }

            int count = 0;
            foreach (var m in targets)
            {
                // 1. Exact name match
                if (_targetReferenceJointPositions.TryGetValue(m.BoneName, out Vector3 targetPos))
                {
                    m.Position = targetPos;
                    m.IsSnapped = true;
                    count++;
                    continue;
                }

                // 2. Mixamo / Canonical map match
                bool foundCan = false;
                foreach (var (mix, uo) in MixamoRetarget.BoneMap)
                {
                    if (string.Equals(m.BoneName, mix, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(m.BoneName, mix.Replace("mixamorig:", ""), StringComparison.OrdinalIgnoreCase))
                    {
                        if (_targetReferenceJointPositions.TryGetValue(uo, out Vector3 canPos))
                        {
                            m.Position = canPos;
                            m.IsSnapped = true;
                            count++;
                            foundCan = true;
                            break;
                        }
                    }
                }
                if (foundCan) continue;

                // 3. Proximity snap: find closest ghost joint within 0.35m
                float minDistSq = 0.85f * 0.85f;
                Vector3 bestPos = Vector3.Zero;
                bool foundClose = false;
                foreach (var kvp in _targetReferenceJointPositions)
                {
                    float dSq = (m.Position - kvp.Value).LengthSquared;
                    if (dSq < minDistSq)
                    {
                        minDistSq = dSq;
                        bestPos = kvp.Value;
                        foundClose = true;
                    }
                }
                if (foundClose)
                {
                    m.Position = bestPos;
                    m.IsSnapped = true;
                    count++;
                }
            }

            UpdateNudValues();
            EnsurePreviewModel();
            if (_liveDeformMeshWithBones)
            {
                UpdateClothingAdaptationDeformation();
            }
            glControl.Invalidate();

            if (lblAdaptTip != null)
            {
                if (_liveDeformMeshWithBones)
                    lblAdaptTip.Text = $"✅ {count} repère(s) aimanté(s) sur le squelette fantôme ! Le maillage suit la nouvelle pose.";
                else
                    lblAdaptTip.Text = $"✅ {count} repère(s) aimanté(s) sur le fantôme ! (Cochez 'Déformer le maillage' si vous voulez adapter le maillage en direct)";
            }
        }

        private void DrawGhostSkeleton(Matrix4 mvp)
        {
            if (_ghostRefBones == null || _ghostRefBones.Count == 0 || _targetReferenceJointPositions.Count == 0) return;

            GL.UseProgram(_shaderLineProg);
            int uMvp = GL.GetUniformLocation(_shaderLineProg, "uMvp");
            int uColor = GL.GetUniformLocation(_shaderLineProg, "uColor");
            GL.UniformMatrix4(uMvp, false, ref mvp);

            // 1. Draw ghost bone lines in cyan/teal
            var lines = new List<float>();
            int nb = _ghostRefBones.Count;
            for (int i = 0; i < nb; i++)
            {
                int pIdx = _ghostRefBones[i].ParentId;
                if (pIdx >= 0 && pIdx < nb && pIdx != i)
                {
                    string pName = _ghostRefBones[pIdx].Name;
                    string cName = _ghostRefBones[i].Name;
                    if (pName.Equals("__Root", StringComparison.OrdinalIgnoreCase) ||
                        pName.Equals("master_h_male", StringComparison.OrdinalIgnoreCase) ||
                        pName.Equals("Object03", StringComparison.OrdinalIgnoreCase) ||
                        cName.Equals("Object03", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (_targetReferenceJointPositions.TryGetValue(pName, out Vector3 p0) &&
                        _targetReferenceJointPositions.TryGetValue(cName, out Vector3 p1))
                    {
                        float dSq = (p1 - p0).LengthSquared;
                        if (dSq > 1e-6f && dSq < 25f)
                        {
                            lines.Add(p0.X); lines.Add(p0.Y); lines.Add(p0.Z);
                            lines.Add(p1.X); lines.Add(p1.Y); lines.Add(p1.Z);
                        }
                    }
                }
            }

            if (lines.Count > 0)
            {
                GL.LineWidth(2.5f);
                Vector4 ghostBoneCol = new Vector4(0.15f, 0.85f, 1.0f, 0.70f);
                GL.Uniform4(uColor, ghostBoneCol);

                int vao = GL.GenVertexArray();
                int vbo = GL.GenBuffer();
                GL.BindVertexArray(vao);
                GL.BindBuffer(BufferTarget.ArrayBuffer, vbo);
                GL.BufferData(BufferTarget.ArrayBuffer, lines.Count * sizeof(float), lines.ToArray(), BufferUsageHint.StreamDraw);

                GL.EnableVertexAttribArray(0);
                GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), 0);

                GL.DrawArrays(OpenTK.Graphics.OpenGL.PrimitiveType.Lines, 0, lines.Count / 3);

                GL.BindVertexArray(0);
                GL.DeleteBuffer(vbo);
                GL.DeleteVertexArray(vao);
            }

            // 2. Draw ghost joint cross markers
            Vector4 ghostJointCol = new Vector4(0.2f, 0.80f, 1.0f, 0.50f);
            Vector4 ghostSnappedCol = new Vector4(0.2f, 1.0f, 0.4f, 0.95f);

            foreach (var kvp in _targetReferenceJointPositions)
            {
                Vector3 tPos = kvp.Value;
                bool isSnapped = _markers.Any(m => (m.Position - tPos).LengthSquared < 0.0004f);
                if (isSnapped)
                {
                    GL.Uniform4(uColor, ghostSnappedCol);
                    DrawCrossMarker(mvp, tPos, 0.045f, ghostSnappedCol);
                    DrawMarkerSelectionBox(mvp, tPos, 0.022f, ghostSnappedCol);
                }
                else
                {
                    GL.Uniform4(uColor, ghostJointCol);
                    DrawCrossMarker(mvp, tPos, 0.035f, ghostJointCol);
                }
            }
        }

        private void SelectAllMarkers()
        {
            CommitPendingNudUndo();
            _selectedMarkerIndices.Clear();
            for (int i = 0; i < _markers.Count; i++)
            {
                _selectedMarkerIndices.Add(i);
            }
            if (_markers.Count > 0)
            {
                _selectedMarkerIndex = 0;
                if (cbJoints != null && cbJoints.Items.Count > 0)
                {
                    cbJoints.SelectedIndex = 0;
                }
            }
            UpdateNudValues();
            glControl.Invalidate();
        }

        private void DeselectAllMarkers()
        {
            CommitPendingNudUndo();
            _selectedMarkerIndices.Clear();
            _selectedMarkerIndex = -1;
            UpdateNudValues();
            glControl.Invalidate();
        }

        private void ScaleSkeletonMarkers(float factor, bool onlySelectedIfMultiple = true)
        {
            if (_markers == null || _markers.Count == 0 || factor <= 0.0001f) return;
            CommitPendingNudUndo();
            PushUndoState($"Échelle squelette x{factor:0.00}");

            List<JointMarker> targets;
            bool isSubset = onlySelectedIfMultiple && _selectedMarkerIndices.Count > 1 && _selectedMarkerIndices.Count < _markers.Count;

            if (isSubset)
            {
                targets = _selectedMarkerIndices.Where(i => i >= 0 && i < _markers.Count).Select(i => _markers[i]).ToList();
            }
            else
            {
                targets = _markers;
            }

            if (targets.Count == 0) return;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            foreach (var m in targets)
            {
                minX = Math.Min(minX, m.Position.X); maxX = Math.Max(maxX, m.Position.X);
                minY = Math.Min(minY, m.Position.Y); maxY = Math.Max(maxY, m.Position.Y);
                minZ = Math.Min(minZ, m.Position.Z); maxZ = Math.Max(maxZ, m.Position.Z);
            }

            Vector3 pivot;
            if (isSubset)
            {
                pivot = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
            }
            else
            {
                // Garder les pieds au sol pour tout le squelette
                pivot = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, minZ);
            }

            foreach (var m in targets)
            {
                m.Position = pivot + (m.Position - pivot) * factor;

                if (isSubset && chkSymmetry != null && chkSymmetry.Checked && !string.IsNullOrEmpty(m.SymmetricBoneName))
                {
                    var sym = _markers.FirstOrDefault(x => string.Equals(x.BoneName, m.SymmetricBoneName, StringComparison.OrdinalIgnoreCase));
                    if (sym != null && !_selectedMarkerIndices.Contains(_markers.IndexOf(sym)))
                    {
                        sym.Position = new Vector3(-m.Position.X, m.Position.Y, m.Position.Z);
                    }
                }
            }

            UpdateNudValues();
            EnsurePreviewModel();
            RefreshAnimatedPoseIfTesting();
            glControl.Invalidate();
        }

        private void AutoFitSkeletonHeightToMesh()
        {
            if (_markers == null || _markers.Count == 0) return;
            if (_baseVertices == null || _baseVertices.Length == 0) return;

            CommitPendingNudUndo();
            PushUndoState("Ajuster hauteur squelette au modèle");

            float meshMinX = float.MaxValue, meshMaxX = float.MinValue;
            float meshMinY = float.MaxValue, meshMaxY = float.MinValue;
            float meshMinZ = float.MaxValue, meshMaxZ = float.MinValue;
            foreach (var v in _baseVertices)
            {
                meshMinX = Math.Min(meshMinX, v.X); meshMaxX = Math.Max(meshMaxX, v.X);
                meshMinY = Math.Min(meshMinY, v.Y); meshMaxY = Math.Max(meshMaxY, v.Y);
                meshMinZ = Math.Min(meshMinZ, v.Z); meshMaxZ = Math.Max(meshMaxZ, v.Z);
            }
            float meshH = meshMaxZ - meshMinZ;
            if (meshH < 0.001f) return;

            float skelMinX = float.MaxValue, skelMaxX = float.MinValue;
            float skelMinY = float.MaxValue, skelMaxY = float.MinValue;
            float skelMinZ = float.MaxValue, skelMaxZ = float.MinValue;
            foreach (var m in _markers)
            {
                skelMinX = Math.Min(skelMinX, m.Position.X); skelMaxX = Math.Max(skelMaxX, m.Position.X);
                skelMinY = Math.Min(skelMinY, m.Position.Y); skelMaxY = Math.Max(skelMaxY, m.Position.Y);
                skelMinZ = Math.Min(skelMinZ, m.Position.Z); skelMaxZ = Math.Max(skelMaxZ, m.Position.Z);
            }
            float skelH = skelMaxZ - skelMinZ;
            if (skelH < 0.001f) return;

            float factor = meshH / skelH;
            Vector3 pivot = new Vector3((skelMinX + skelMaxX) * 0.5f, (skelMinY + skelMaxY) * 0.5f, skelMinZ);
            foreach (var m in _markers)
            {
                m.Position = pivot + (m.Position - pivot) * factor;
            }

            float deltaX = ((meshMinX + meshMaxX) * 0.5f) - pivot.X;
            float deltaY = ((meshMinY + meshMaxY) * 0.5f) - pivot.Y;
            float deltaZ = meshMinZ - skelMinZ;

            var shift = new Vector3(deltaX, deltaY, deltaZ);
            foreach (var m in _markers)
            {
                m.Position += shift;
            }

            UpdateNudValues();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void AutoCenterSkeletonToMesh()
        {
            if (_markers == null || _markers.Count == 0) return;
            if (_baseVertices == null || _baseVertices.Length == 0) return;

            CommitPendingNudUndo();
            PushUndoState("Centrer squelette sur modèle");

            float meshMinX = float.MaxValue, meshMaxX = float.MinValue;
            float meshMinY = float.MaxValue, meshMaxY = float.MinValue;
            float meshMinZ = float.MaxValue, meshMaxZ = float.MinValue;
            foreach (var v in _baseVertices)
            {
                meshMinX = Math.Min(meshMinX, v.X); meshMaxX = Math.Max(meshMaxX, v.X);
                meshMinY = Math.Min(meshMinY, v.Y); meshMaxY = Math.Max(meshMinY, v.Y);
                meshMinZ = Math.Min(meshMinZ, v.Z); meshMaxZ = Math.Max(meshMaxZ, v.Z);
            }

            float skelMinX = float.MaxValue, skelMaxX = float.MinValue;
            float skelMinY = float.MaxValue, skelMaxY = float.MinValue;
            float skelMinZ = float.MaxValue, skelMaxZ = float.MinValue;
            foreach (var m in _markers)
            {
                skelMinX = Math.Min(skelMinX, m.Position.X); skelMaxX = Math.Max(skelMaxX, m.Position.X);
                skelMinY = Math.Min(skelMinY, m.Position.Y); skelMaxY = Math.Max(skelMaxY, m.Position.Y);
                skelMinZ = Math.Min(skelMinZ, m.Position.Z); skelMaxZ = Math.Max(skelMaxZ, m.Position.Z);
            }

            float deltaX = ((meshMinX + meshMaxX) * 0.5f) - ((skelMinX + skelMaxX) * 0.5f);
            float deltaY = ((meshMinY + meshMaxY) * 0.5f) - ((skelMinY + skelMaxY) * 0.5f);
            float deltaZ = meshMinZ - skelMinZ;

            var shift = new Vector3(deltaX, deltaY, deltaZ);
            foreach (var m in _markers)
            {
                m.Position += shift;
            }

            UpdateNudValues();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void RebakeModelTransform()
        {
            if (_rawParts.Count > 0)
            {
                var scaleMat = Matrix4.CreateScale(_mirrorX ? -_scale : _scale, _scale, _scale);
                var rotMat = Matrix4.CreateRotationX(MathHelper.DegreesToRadians(_rotX)) *
                             Matrix4.CreateRotationY(MathHelper.DegreesToRadians(_rotY)) *
                             Matrix4.CreateRotationZ(MathHelper.DegreesToRadians(_rotZ));
                var transMat = Matrix4.CreateTranslation(_offset);
                var mat = scaleMat * rotMat * transMat;
                var normalMat = rotMat;

                _modelParts.Clear();
                var allVerts = new List<Vector3>();
                var allNorms = new List<Vector3>();
                var allUVs = new List<Vector2>();
                var allIndices = new List<int>();
                var allSkin = new List<VertexInfluence[]>();

                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;

                foreach (var raw in _rawParts)
                {
                    int nVerts = raw.RawVertices.Length;
                    var bakedVerts = new Vector3[nVerts];
                    var bakedNorms = new Vector3[nVerts];

                    for (int i = 0; i < nVerts; i++)
                    {
                        var v = Vector3.TransformPosition(raw.RawVertices[i], mat);
                        bakedVerts[i] = v;

                        minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                        minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
                        minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);

                        if (raw.RawNormals != null && i < raw.RawNormals.Length)
                            bakedNorms[i] = Vector3.TransformNormal(raw.RawNormals[i], normalMat).Normalized();
                        else
                            bakedNorms[i] = Vector3.UnitZ;
                    }

                    var part = new GrannyModelPart
                    {
                        Name = raw.Name,
                        MaterialName = raw.MaterialName,
                        Color = raw.Color,
                        TextureName = raw.TextureName,
                        NormalMapName = raw.NormalMapName,
                        Vertices = bakedVerts,
                        Normals = bakedNorms,
                        UVs = raw.UVs,
                        Indices = raw.Indices,
                        Skin = raw.Skin != null ? (VertexInfluence[][])raw.Skin.Clone() : null
                    };
                    _modelParts.Add(part);

                    int baseIdx = allVerts.Count;
                    allVerts.AddRange(bakedVerts);
                    allNorms.AddRange(bakedNorms);
                    if (raw.UVs != null) allUVs.AddRange(raw.UVs);
                    else allUVs.AddRange(Enumerable.Repeat(Vector2.Zero, nVerts));

                    if (raw.Indices != null)
                    {
                        for (int i = 0; i < raw.Indices.Length; i++)
                            allIndices.Add(baseIdx + raw.Indices[i]);
                    }

                    if (raw.Skin != null && raw.Skin.Length == nVerts)
                        allSkin.AddRange(raw.Skin);
                    else
                        allSkin.AddRange(Enumerable.Repeat(Array.Empty<VertexInfluence>(), nVerts));
                }

                _baseVertices = allVerts.ToArray();
                _baseNormals = allNorms.ToArray();
                _rawUVs = allUVs.ToArray();
                _indices = allIndices.ToArray();
                _rawSkin = allSkin.ToArray();

                float w = maxX - minX;
                float d = maxY - minY;
                float h = maxZ - minZ;
                lblBoundsInfo.Text = $"Taille : Largeur={w:F2}m | Prof={d:F2}m | Hauteur={h:F2}m (Pieds Z: {minZ:F2}m)";

                if (_indices != null)
                {
                    _meshVertexCount = _indices.Length;
                    _interleaved = new float[_meshVertexCount * 8];
                    for (int i = 0; i < _meshVertexCount; i++)
                    {
                        int vi = _indices[i];
                        var pos = _baseVertices[vi];
                        var norm = _baseNormals[vi];
                        var uv = (_rawUVs != null && vi < _rawUVs.Length) ? _rawUVs[vi] : Vector2.Zero;

                        int off = i * 8;
                        _interleaved[off + 0] = pos.X;
                        _interleaved[off + 1] = pos.Y;
                        _interleaved[off + 2] = pos.Z;
                        _interleaved[off + 3] = norm.X;
                        _interleaved[off + 4] = norm.Y;
                        _interleaved[off + 5] = norm.Z;
                        _interleaved[off + 6] = uv.X;
                        _interleaved[off + 7] = uv.Y;
                    }

                    UploadMeshToGl();
                }
                return;
            }

            if (_rawVertices == null || _rawVertices.Length == 0) return;

            int n = _rawVertices.Length;
            _baseVertices = new Vector3[n];
            _baseNormals = new Vector3[n];

            var scaleMatFallback = Matrix4.CreateScale(_mirrorX ? -_scale : _scale, _scale, _scale);
            var rotMatFallback = Matrix4.CreateRotationX(MathHelper.DegreesToRadians(_rotX)) *
                         Matrix4.CreateRotationY(MathHelper.DegreesToRadians(_rotY)) *
                         Matrix4.CreateRotationZ(MathHelper.DegreesToRadians(_rotZ));
            var transMatFallback = Matrix4.CreateTranslation(_offset);
            var matFallback = scaleMatFallback * rotMatFallback * transMatFallback;
            var normalMatFallback = rotMatFallback;

            float minXf = float.MaxValue, maxXf = float.MinValue;
            float minYf = float.MaxValue, maxYf = float.MinValue;
            float minZf = float.MaxValue, maxZf = float.MinValue;

            for (int i = 0; i < n; i++)
            {
                var v = Vector3.TransformPosition(_rawVertices[i], matFallback);
                _baseVertices[i] = v;

                minXf = Math.Min(minXf, v.X); maxXf = Math.Max(maxXf, v.X);
                minYf = Math.Min(minYf, v.Y); maxYf = Math.Max(maxYf, v.Y);
                minZf = Math.Min(minZf, v.Z); maxZf = Math.Max(maxZf, v.Z);

                if (_rawNormals != null && i < _rawNormals.Length)
                {
                    _baseNormals[i] = Vector3.TransformNormal(_rawNormals[i], normalMatFallback).Normalized();
                }
                else
                {
                    _baseNormals[i] = Vector3.UnitZ;
                }
            }

            float wf = maxXf - minXf;
            float df = maxYf - minYf;
            float hf = maxZf - minZf;
            lblBoundsInfo.Text = $"Taille : Largeur={wf:F2}m | Prof={df:F2}m | Hauteur={hf:F2}m (Pieds Z: {minZf:F2}m)";

            if (_indices != null)
            {
                _meshVertexCount = _indices.Length;
                _interleaved = new float[_meshVertexCount * 8];
                for (int i = 0; i < _meshVertexCount; i++)
                {
                    int vi = _indices[i];
                    var pos = _baseVertices[vi];
                    var norm = _baseNormals[vi];
                    var uv = (_rawUVs != null && vi < _rawUVs.Length) ? _rawUVs[vi] : Vector2.Zero;

                    int off = i * 8;
                    _interleaved[off + 0] = pos.X;
                    _interleaved[off + 1] = pos.Y;
                    _interleaved[off + 2] = pos.Z;
                    _interleaved[off + 3] = norm.X;
                    _interleaved[off + 4] = norm.Y;
                    _interleaved[off + 5] = norm.Z;
                    _interleaved[off + 6] = uv.X;
                    _interleaved[off + 7] = uv.Y;
                }

                UploadMeshToGl();
            }
        }

        private void ChooseCustomSkeleton()
        {
            using var dlg = new VdChooseMapDialog(_basePath);
            if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedModel != null)
            {
                _customSkeletonPath = dlg.SelectedModel.MeshPath;
                _customSkeletonName = dlg.SelectedModel.DisplayName;
                rbCustom.Text = $"Créature : {_customSkeletonName}";
                rbCustom.Checked = true;
                if (_hasImportedRig)
                {
                    SetGhostTargetSkeleton(_customSkeletonPath, _customSkeletonName);
                }
                else
                {
                    OnSkeletonChangedCreature(_customSkeletonPath, _customSkeletonName);
                }
            }
            else
            {
                if (string.IsNullOrEmpty(_customSkeletonPath))
                {
                    rbMale.Checked = true;
                }
            }
        }

        private void OnSkeletonChanged(bool isFemale)
        {
            if (!_isApplyingUndoRedo)
            {
                CommitPendingNudUndo();
                PushUndoState(isFemale ? "Squelette Femme" : "Squelette Homme");
            }

            string maleRef = Path.Combine(_basePath, "Humans", "H_Male_Lod2.grn");
            string femaleRef = Path.Combine(_basePath, "Humans", "H_Female_Lod2.grn");
            if (!File.Exists(maleRef)) maleRef = Path.Combine(Granny3DControl.BasePath, "Humans", "H_Male_Lod2.grn");
            if (!File.Exists(femaleRef)) femaleRef = Path.Combine(Granny3DControl.BasePath, "Humans", "H_Female_Lod2.grn");

            _refPath = isFemale && File.Exists(femaleRef) ? femaleRef : maleRef;
            InitializeDefaultMarkers();
            var oldBones = (_previewModel != null && _previewModel.Bones.Count > 0) ? _previewModel.Bones : _liveOriginalBones;
            LoadReferenceBones();
            RemapSkinToRefBones(oldBones);
            _previewModel = null;
            EnsurePreviewModel();
            PopulateTestAnimations();
            glControl.Invalidate();
        }

        private void OnSkeletonChangedCreature(string meshPath, string displayName)
        {
            if (string.IsNullOrEmpty(meshPath) || !File.Exists(meshPath)) return;

            if (!_isApplyingUndoRedo)
            {
                CommitPendingNudUndo();
                PushUndoState($"Squelette Créature : {displayName}");
            }

            _refPath = meshPath;
            _customSkeletonPath = meshPath;
            _customSkeletonName = !string.IsNullOrEmpty(displayName) ? displayName : Path.GetFileNameWithoutExtension(meshPath);

            if (lblSkeletonName != null)
            {
                lblSkeletonName.Text = $"Squelette actif : {_customSkeletonName} ({Path.GetFileName(meshPath)})";
            }

            LoadReferenceBones();
            RemapSkinToRefBones(_liveOriginalBones ?? (_previewModel != null ? _previewModel.Bones : null));
            InitializeMarkersFromCreatureBones(_refBones);
            _previewModel = null;
            EnsurePreviewModel();
            PopulateTestAnimations();
            glControl.Invalidate();
        }

        // Remap the mesh skin weights from an old skeleton (by name) to the current
        // _refBones. Needed when switching the target skeleton (e.g. tunic's partial
        // 21-bone rig -> full H_Male 43-bone rig): otherwise the old bone indices point
        // at unrelated bones and deforming/snapping moves the wrong parts of the mesh.
        private void RemapSkinToRefBones(List<GrannyBone>? oldBones)
        {
            if (oldBones == null || oldBones.Count == 0 || _refBones == null || _refBones.Count == 0) return;

            var nameToNew = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _refBones.Count; i++)
                if (!string.IsNullOrEmpty(_refBones[i].Name))
                    nameToNew[_refBones[i].Name] = i;

            void Remap(VertexInfluence[]? infs)
            {
                if (infs == null) return;
                for (int k = 0; k < infs.Length; k++)
                {
                    int oldIdx = infs[k].BoneId;
                    if (oldIdx < 0 || oldIdx >= oldBones.Count) continue;
                    string bName = oldBones[oldIdx].Name;
                    if (!string.IsNullOrEmpty(bName) && nameToNew.TryGetValue(bName, out int newIdx))
                        infs[k] = new VertexInfluence { BoneId = newIdx, Weight = infs[k].Weight };
                }
            }

            if (_modelParts != null)
                foreach (var part in _modelParts)
                    if (part.Skin != null)
                        foreach (var infs in part.Skin) Remap(infs);

            if (_rawParts != null)
                foreach (var raw in _rawParts)
                    if (raw.Skin != null)
                        foreach (var infs in raw.Skin) Remap(infs);

            if (_rawSkin != null)
                foreach (var infs in _rawSkin) Remap(infs);
        }

        private void InitializeMarkersFromCreatureBones(List<GrannyBone> bones)
        {
            _markers.Clear();
            if (bones == null || bones.Count == 0) return;

            int nb = bones.Count;
            for (int i = 0; i < nb; i++) bones[i].Id = i;

            var worldPos = new Vector3[nb];
            var worldMat = new Matrix4[nb];

            for (int i = 0; i < nb; i++)
            {
                var inv = bones[i].InverseBindMatrix;
                if (Math.Abs(inv.Determinant) > 1e-5f)
                {
                    worldMat[i] = Matrix4.Invert(inv);
                    worldPos[i] = worldMat[i].Row3.Xyz;
                }
            }

            var children = new List<int>[nb];
            for (int i = 0; i < nb; i++) children[i] = new List<int>();
            var roots = new List<int>();

            for (int i = 0; i < nb; i++)
            {
                int p = GetParentIndex(bones, i);
                if (p >= 0 && p < nb && p != i)
                    children[p].Add(i);
                else
                    roots.Add(i);
            }

            void ComputeFk(int idx)
            {
                if (worldPos[idx] == Vector3.Zero && Math.Abs(bones[idx].InverseBindMatrix.Determinant) <= 1e-5f)
                {
                    int p = GetParentIndex(bones, idx);
                    var local = new Matrix4(bones[idx].LocalScaleShear) * Matrix4.CreateFromQuaternion(bones[idx].LocalRotation) * Matrix4.CreateTranslation(bones[idx].LocalPosition);
                    if (p >= 0 && p < nb && p != idx)
                        worldMat[idx] = local * worldMat[p];
                    else
                        worldMat[idx] = local;
                    worldPos[idx] = worldMat[idx].Row3.Xyz;
                }

                foreach (int child in children[idx])
                    ComputeFk(child);
            }

            foreach (int r in roots)
                ComputeFk(r);

            bool hasHorseLegs = bones.Any(b => b.Name.IndexOf("HorseLink", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                               b.Name.IndexOf("centaur", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                               b.Name.IndexOf("horse", StringComparison.OrdinalIgnoreCase) >= 0);

            for (int i = 0; i < nb; i++)
            {
                var b = bones[i];
                string? pName = (b.ParentId >= 0 && b.ParentId < nb) ? bones[b.ParentId].Name : null;
                string bName = b.Name;

                // Skip camera and lighting dummy objects
                if (bName.StartsWith("camera", StringComparison.OrdinalIgnoreCase) ||
                    bName.StartsWith("Spot", StringComparison.OrdinalIgnoreCase) ||
                    bName.StartsWith("Omni", StringComparison.OrdinalIgnoreCase) ||
                    bName.StartsWith("Dummyca", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Symmetry detection: L <-> R and Ponytail1 (Right) <-> Ponytail2 (Left)
                string? symName = GetSymmetricBoneName(bName);
                if (symName != null && !bones.Any(x => string.Equals(x.Name, symName, StringComparison.OrdinalIgnoreCase)))
                    symName = null;

                Color col = GetCreatureMarkerColor(bName, i, nb);
                string friendlyName = GetFriendlyBoneDisplayName(b.Name, isCreature: hasHorseLegs);

                _markers.Add(new JointMarker
                {
                    BoneName = b.Name,
                    DisplayName = friendlyName,
                    Position = worldPos[i],
                    ParentName = pName,
                    SymmetricBoneName = symName,
                    Color = col
                });
            }

            // Check if Centaur / creature with ponytail arms on torso:
            bool hasCentaurArms = _markers.Any(m => m.BoneName.StartsWith("Bip01 Ponytail1", StringComparison.OrdinalIgnoreCase)) &&
                                  _markers.Any(m => m.BoneName.StartsWith("Bip01 Neck", StringComparison.OrdinalIgnoreCase));

            if (hasCentaurArms && _baseVertices != null && _baseVertices.Length > 0)
            {
                // If mesh has vertices in T-pose (lateral arm extension):
                bool isMeshTPose = _baseVertices.Any(v => Math.Abs(v.X) > 0.40f && v.Z > 1.25f);
                if (isMeshTPose)
                {
                    AlignArmsToHorizontalTPose(silent: true);
                }
            }

            RefreshJointsCombo();
        }

        public static string? GetSymmetricBoneName(string boneName)
        {
            if (string.IsNullOrEmpty(boneName)) return null;
            if (boneName.Contains(" L ")) return boneName.Replace(" L ", " R ");
            if (boneName.Contains(" R ")) return boneName.Replace(" R ", " L ");
            if (boneName.Contains("_L_")) return boneName.Replace("_L_", "_R_");
            if (boneName.Contains("_R_")) return boneName.Replace("_R_", "_L_");
            if (boneName.Contains("_l_")) return boneName.Replace("_l_", "_r_");
            if (boneName.Contains("_r_")) return boneName.Replace("_r_", "_l_");
            if (boneName.Contains("Ponytail1")) return boneName.Replace("Ponytail1", "Ponytail2");
            if (boneName.Contains("Ponytail2")) return boneName.Replace("Ponytail2", "Ponytail1");
            if (boneName.StartsWith("Left", StringComparison.OrdinalIgnoreCase)) return "Right" + boneName.Substring(4);
            if (boneName.StartsWith("Right", StringComparison.OrdinalIgnoreCase)) return "Left" + boneName.Substring(5);
            if (boneName.EndsWith("_l", StringComparison.OrdinalIgnoreCase)) return boneName.Substring(0, boneName.Length - 2) + "_r";
            if (boneName.EndsWith("_r", StringComparison.OrdinalIgnoreCase)) return boneName.Substring(0, boneName.Length - 2) + "_l";

            // Daemon wing symmetry: Daemon L Wing* <-> Daemon R Wing*
            if (boneName.StartsWith("Daemon L ", StringComparison.OrdinalIgnoreCase)) return "Daemon R " + boneName.Substring(9);
            if (boneName.StartsWith("Daemon R ", StringComparison.OrdinalIgnoreCase)) return "Daemon L " + boneName.Substring(9);

            // Four-Armed Demon: Lower extra arms (UpperArm 02 / UpperArm 03, Forearm 02 / Forearm 03)
            if (boneName.Contains("UpperArm 02")) return boneName.Replace("UpperArm 02", "UpperArm 03");
            if (boneName.Contains("UpperArm 03")) return boneName.Replace("UpperArm 03", "UpperArm 02");
            if (boneName.Contains("Forearm 02")) return boneName.Replace("Forearm 02", "Forearm 03");
            if (boneName.Contains("Forearm 03")) return boneName.Replace("Forearm 03", "Forearm 02");

            // Dragon / Wyvern / Ethereal Warrior wing symmetries
            if (boneName.Equals("Box01", StringComparison.OrdinalIgnoreCase)) return "Box06";
            if (boneName.Equals("Box02", StringComparison.OrdinalIgnoreCase)) return "Box05";
            if (boneName.Equals("Box03", StringComparison.OrdinalIgnoreCase)) return "Box04";
            if (boneName.Equals("Box04", StringComparison.OrdinalIgnoreCase)) return "Box03";
            if (boneName.Equals("Box05", StringComparison.OrdinalIgnoreCase)) return "Box02";
            if (boneName.Equals("Box06", StringComparison.OrdinalIgnoreCase)) return "Box01";
            if (boneName.Equals("Box07", StringComparison.OrdinalIgnoreCase)) return "Box04";
            if (boneName.Equals("Box08", StringComparison.OrdinalIgnoreCase)) return "Box03";
            if (boneName.Equals("Box09", StringComparison.OrdinalIgnoreCase)) return "Box04";
            if (boneName.Equals("Box10", StringComparison.OrdinalIgnoreCase)) return "Box05";

            // Giant Spider (Arachnids_Spider_Giant) 8-leg symmetry:
            // Right legs (Bone20-22, Bone24-26, Bone28-30, Bone32-34) <-> Left legs (Bone16-18, Bone12-14, Bone08-10, Bone04-06)
            if (boneName.Equals("Bone32", StringComparison.OrdinalIgnoreCase)) return "Bone04";
            if (boneName.Equals("Bone33", StringComparison.OrdinalIgnoreCase)) return "Bone05";
            if (boneName.Equals("Bone34", StringComparison.OrdinalIgnoreCase)) return "Bone06";
            if (boneName.Equals("Bone28", StringComparison.OrdinalIgnoreCase)) return "Bone08";
            if (boneName.Equals("Bone29", StringComparison.OrdinalIgnoreCase)) return "Bone09";
            if (boneName.Equals("Bone30", StringComparison.OrdinalIgnoreCase)) return "Bone10";
            if (boneName.Equals("Bone24", StringComparison.OrdinalIgnoreCase)) return "Bone12";
            if (boneName.Equals("Bone25", StringComparison.OrdinalIgnoreCase)) return "Bone13";
            if (boneName.Equals("Bone26", StringComparison.OrdinalIgnoreCase)) return "Bone14";
            if (boneName.Equals("Bone20", StringComparison.OrdinalIgnoreCase)) return "Bone16";
            if (boneName.Equals("Bone21", StringComparison.OrdinalIgnoreCase)) return "Bone17";
            if (boneName.Equals("Bone22", StringComparison.OrdinalIgnoreCase)) return "Bone18";

            if (boneName.Equals("Bone04", StringComparison.OrdinalIgnoreCase)) return "Bone32";
            if (boneName.Equals("Bone05", StringComparison.OrdinalIgnoreCase)) return "Bone33";
            if (boneName.Equals("Bone06", StringComparison.OrdinalIgnoreCase)) return "Bone34";
            if (boneName.Equals("Bone08", StringComparison.OrdinalIgnoreCase)) return "Bone28";
            if (boneName.Equals("Bone09", StringComparison.OrdinalIgnoreCase)) return "Bone29";
            if (boneName.Equals("Bone10", StringComparison.OrdinalIgnoreCase)) return "Bone30";
            if (boneName.Equals("Bone12", StringComparison.OrdinalIgnoreCase)) return "Bone24";
            if (boneName.Equals("Bone13", StringComparison.OrdinalIgnoreCase)) return "Bone25";
            if (boneName.Equals("Bone14", StringComparison.OrdinalIgnoreCase)) return "Bone26";
            if (boneName.Equals("Bone16", StringComparison.OrdinalIgnoreCase)) return "Bone20";
            if (boneName.Equals("Bone17", StringComparison.OrdinalIgnoreCase)) return "Bone21";
            if (boneName.Equals("Bone18", StringComparison.OrdinalIgnoreCase)) return "Bone22";

            // Terathan fangs
            if (boneName.Equals("bone_fang_R", StringComparison.OrdinalIgnoreCase)) return "bone_fangs_L";
            if (boneName.Equals("bone_fangs_L", StringComparison.OrdinalIgnoreCase)) return "bone_fang_R";

            return null;
        }

        public static string GetFriendlyBoneDisplayName(string boneName, bool isCreature = false)
        {
            if (string.IsNullOrEmpty(boneName)) return string.Empty;

            // Jaw & Tail (Ratman, Lizardman, Dragons, etc.)
            if (boneName.Equals("Jaw_Upper", StringComparison.OrdinalIgnoreCase)) return "Mâchoire Supérieure [Jaw_Upper]";
            if (boneName.Equals("Jaw_Lower", StringComparison.OrdinalIgnoreCase)) return "Mâchoire Inférieure [Jaw_Lower]";
            if (boneName.Equals("Bip01 Tail", StringComparison.OrdinalIgnoreCase)) return "Queue - Base [Bip01 Tail]";
            if (boneName.Equals("Bip01 Tail1", StringComparison.OrdinalIgnoreCase)) return "Queue - Segment 1 [Bip01 Tail1]";
            if (boneName.Equals("Bip01 Tail2", StringComparison.OrdinalIgnoreCase)) return "Queue - Segment 2 [Bip01 Tail2]";
            if (boneName.Equals("Bip01 Tail3", StringComparison.OrdinalIgnoreCase)) return "Queue - Segment 3 [Bip01 Tail3]";
            if (boneName.Equals("Bip01 Tail4", StringComparison.OrdinalIgnoreCase)) return "Queue - Segment 4 [Bip01 Tail4]";

            // Wings (Daemon, Gargoyle, Dragon, etc.)
            if (boneName.Contains("MainWing", StringComparison.OrdinalIgnoreCase) || boneName.Contains("Wing", StringComparison.OrdinalIgnoreCase))
            {
                string side = boneName.Contains(" L ") || boneName.Contains(" L") ? "G" : (boneName.Contains(" R ") || boneName.Contains(" R") ? "D" : "");
                string sideTxt = !string.IsNullOrEmpty(side) ? $" {side}" : "";
                return $"Aile{sideTxt} ({boneName})";
            }
            if (boneName.StartsWith("Box0", StringComparison.OrdinalIgnoreCase) || boneName.StartsWith("Box10", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(boneName.Substring(3), out int boxNum))
                {
                    if (boxNum >= 1 && boxNum <= 5) return $"Aile Dragon G - Segment {boxNum} [{boneName}]";
                    if (boxNum >= 6 && boxNum <= 10) return $"Aile Dragon D - Segment {boxNum - 5} [{boneName}]";
                }
            }

            // Terathan spider fangs
            if (boneName.Equals("bone_fang_R", StringComparison.OrdinalIgnoreCase)) return "Chélicère / Crochet D [bone_fang_R]";
            if (boneName.Equals("bone_fangs_L", StringComparison.OrdinalIgnoreCase)) return "Chélicère / Crochet G [bone_fangs_L]";

            // Spider body & 8 legs (Arachnids_Spider_Giant)
            if (boneName.Equals("Bone01", StringComparison.OrdinalIgnoreCase)) return "Corps / Céphalothorax [Bone01]";
            if (boneName.Equals("Bone02", StringComparison.OrdinalIgnoreCase)) return "Tête / Mandibules [Bone02]";
            // Right legs
            if (boneName.Equals("Bone32", StringComparison.OrdinalIgnoreCase)) return "Patte Av-D - Base [Bone32]";
            if (boneName.Equals("Bone33", StringComparison.OrdinalIgnoreCase)) return "Patte Av-D - Cuisse [Bone33]";
            if (boneName.Equals("Bone34", StringComparison.OrdinalIgnoreCase)) return "Patte Av-D - Pointe [Bone34]";
            if (boneName.Equals("Bone28", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Av-D - Base [Bone28]";
            if (boneName.Equals("Bone29", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Av-D - Cuisse [Bone29]";
            if (boneName.Equals("Bone30", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Av-D - Pointe [Bone30]";
            if (boneName.Equals("Bone24", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Ar-D - Base [Bone24]";
            if (boneName.Equals("Bone25", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Ar-D - Cuisse [Bone25]";
            if (boneName.Equals("Bone26", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Ar-D - Pointe [Bone26]";
            if (boneName.Equals("Bone20", StringComparison.OrdinalIgnoreCase)) return "Patte Ar-D - Base [Bone20]";
            if (boneName.Equals("Bone21", StringComparison.OrdinalIgnoreCase)) return "Patte Ar-D - Cuisse [Bone21]";
            if (boneName.Equals("Bone22", StringComparison.OrdinalIgnoreCase)) return "Patte Ar-D - Pointe [Bone22]";
            // Left legs
            if (boneName.Equals("Bone04", StringComparison.OrdinalIgnoreCase)) return "Patte Av-G - Base [Bone04]";
            if (boneName.Equals("Bone05", StringComparison.OrdinalIgnoreCase)) return "Patte Av-G - Cuisse [Bone05]";
            if (boneName.Equals("Bone06", StringComparison.OrdinalIgnoreCase)) return "Patte Av-G - Pointe [Bone06]";
            if (boneName.Equals("Bone08", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Av-G - Base [Bone08]";
            if (boneName.Equals("Bone09", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Av-G - Cuisse [Bone09]";
            if (boneName.Equals("Bone10", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Av-G - Pointe [Bone10]";
            if (boneName.Equals("Bone12", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Ar-G - Base [Bone12]";
            if (boneName.Equals("Bone13", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Ar-G - Cuisse [Bone13]";
            if (boneName.Equals("Bone14", StringComparison.OrdinalIgnoreCase)) return "Patte Mil-Ar-G - Pointe [Bone14]";
            if (boneName.Equals("Bone16", StringComparison.OrdinalIgnoreCase)) return "Patte Ar-G - Base [Bone16]";
            if (boneName.Equals("Bone17", StringComparison.OrdinalIgnoreCase)) return "Patte Ar-G - Cuisse [Bone17]";
            if (boneName.Equals("Bone18", StringComparison.OrdinalIgnoreCase)) return "Patte Ar-G - Pointe [Bone18]";

            // Centaur / Creature Ponytail chains (human arms on bust)
            if (boneName.Equals("Bip01 Ponytail1", StringComparison.OrdinalIgnoreCase)) return "Épaule D Humaine [Ponytail1]";
            if (boneName.Equals("Bip01 Ponytail11", StringComparison.OrdinalIgnoreCase)) return "Bras D Humain [Ponytail11]";
            if (boneName.Equals("Bip01 Ponytail12", StringComparison.OrdinalIgnoreCase)) return "Coude D Humain [Ponytail12]";
            if (boneName.Equals("Bip01 Ponytail13", StringComparison.OrdinalIgnoreCase)) return "Poignet D Humain [Ponytail13]";
            if (boneName.Equals("Bip01 Ponytail14", StringComparison.OrdinalIgnoreCase)) return "Main D Humaine [Ponytail14]";
            if (boneName.Equals("CP_Grasp_RHand", StringComparison.OrdinalIgnoreCase)) return "Point d'Attache Main D [CP_Grasp_RHand]";

            if (boneName.Equals("Bip01 Ponytail2", StringComparison.OrdinalIgnoreCase)) return "Épaule G Humaine [Ponytail2]";
            if (boneName.Equals("Bip01 Ponytail21", StringComparison.OrdinalIgnoreCase)) return "Bras G Humain [Ponytail21]";
            if (boneName.Equals("Bip01 Ponytail22", StringComparison.OrdinalIgnoreCase)) return "Coude G Humain [Ponytail22]";
            if (boneName.Equals("Bip01 Ponytail23", StringComparison.OrdinalIgnoreCase)) return "Poignet G Humain [Ponytail23]";
            if (boneName.Equals("Bip01 Ponytail24", StringComparison.OrdinalIgnoreCase)) return "Main G Humaine [Ponytail24]";
            if (boneName.Equals("CP_Grasp_LHand", StringComparison.OrdinalIgnoreCase)) return "Point d'Attache Main G [CP_Grasp_LHand]";

            // Centaur torso chain
            if (boneName.Equals("Bip01 Neck1", StringComparison.OrdinalIgnoreCase)) return "Bas du Torse Humain [Neck1]";
            if (boneName.Equals("Bip01 Neck2", StringComparison.OrdinalIgnoreCase)) return "Milieu du Buste Humain [Neck2]";
            if (boneName.Equals("Bip01 Neck3", StringComparison.OrdinalIgnoreCase)) return "Haut Buste / Clavicules Humaines [Neck3]";

            if (isCreature)
            {
                // Horse / Quadruped front legs (labeled as Clavicle/UpperArm in 3ds Max biped)
                if (boneName.Equals("Bip01 R Clavicle", StringComparison.OrdinalIgnoreCase)) return "Cheval - Épaule/Omoplate D (Patte Avant)";
                if (boneName.Equals("Bip01 R UpperArm", StringComparison.OrdinalIgnoreCase)) return "Cheval - Haut Patte Avant D";
                if (boneName.Equals("Bip01 R Forearm", StringComparison.OrdinalIgnoreCase)) return "Cheval - Genou/Avant-bras D";
                if (boneName.Equals("Bip01 R Hand", StringComparison.OrdinalIgnoreCase)) return "Cheval - Boulet/Cheville Avant D";
                if (boneName.Equals("Bip01 R Finger0", StringComparison.OrdinalIgnoreCase)) return "Cheval - Sabot Avant D";

                if (boneName.Equals("Bip01 L Clavicle", StringComparison.OrdinalIgnoreCase)) return "Cheval - Épaule/Omoplate G (Patte Avant)";
                if (boneName.Equals("Bip01 L UpperArm", StringComparison.OrdinalIgnoreCase)) return "Cheval - Haut Patte Avant G";
                if (boneName.Equals("Bip01 L Forearm", StringComparison.OrdinalIgnoreCase)) return "Cheval - Genou/Avant-bras G";
                if (boneName.Equals("Bip01 L Hand", StringComparison.OrdinalIgnoreCase)) return "Cheval - Boulet/Cheville Avant G";
                if (boneName.Equals("Bip01 L Finger0", StringComparison.OrdinalIgnoreCase)) return "Cheval - Sabot Avant G";

                if (boneName.Equals("Bip01 Neck", StringComparison.OrdinalIgnoreCase)) return "Cheval - Encolure / Garrot";
                if (boneName.Equals("Bip01 Pelvis", StringComparison.OrdinalIgnoreCase)) return "Cheval - Croupe / Bassin";
                if (boneName.Equals("Bip01 Spine", StringComparison.OrdinalIgnoreCase)) return "Cheval - Dos Arrière";
                if (boneName.Equals("Bip01 Spine1", StringComparison.OrdinalIgnoreCase)) return "Cheval - Dos Avant";

                if (boneName.Equals("Bip01 R Thigh", StringComparison.OrdinalIgnoreCase)) return "Cheval - Cuisse Arrière D";
                if (boneName.Equals("Bip01 R Calf", StringComparison.OrdinalIgnoreCase)) return "Cheval - Jambe Arrière D";
                if (boneName.Equals("Bip01 R HorseLink", StringComparison.OrdinalIgnoreCase)) return "Cheval - Jarret Arrière D";
                if (boneName.Equals("Bip01 R Foot", StringComparison.OrdinalIgnoreCase)) return "Cheval - Boulet Arrière D";
                if (boneName.Equals("Bip01 R Toe0", StringComparison.OrdinalIgnoreCase)) return "Cheval - Sabot Arrière D";

                if (boneName.Equals("Bip01 L Thigh", StringComparison.OrdinalIgnoreCase)) return "Cheval - Cuisse Arrière G";
                if (boneName.Equals("Bip01 L Calf", StringComparison.OrdinalIgnoreCase)) return "Cheval - Jambe Arrière G";
                if (boneName.Equals("Bip01 L HorseLink", StringComparison.OrdinalIgnoreCase)) return "Cheval - Jarret Arrière G";
                if (boneName.Equals("Bip01 L Foot", StringComparison.OrdinalIgnoreCase)) return "Cheval - Boulet Arrière G";
                if (boneName.Equals("Bip01 L Toe0", StringComparison.OrdinalIgnoreCase)) return "Cheval - Sabot Arrière G";

                if (boneName.Equals("Bip01 Tail", StringComparison.OrdinalIgnoreCase)) return "Cheval - Queue (Base)";
                if (boneName.Equals("Bip01 Tail1", StringComparison.OrdinalIgnoreCase)) return "Cheval - Queue (Milieu)";
                if (boneName.Equals("Bip01 Tail2", StringComparison.OrdinalIgnoreCase)) return "Cheval - Queue (Pointe)";
            }
            else
            {
                if (boneName.Equals("Bip01 R Clavicle", StringComparison.OrdinalIgnoreCase)) return "Clavicule / Épaule D";
                if (boneName.Equals("Bip01 R UpperArm", StringComparison.OrdinalIgnoreCase)) return "Bras D (Humérus)";
                if (boneName.Equals("Bip01 R Forearm", StringComparison.OrdinalIgnoreCase)) return "Avant-bras D (Coude)";
                if (boneName.Equals("Bip01 R Hand", StringComparison.OrdinalIgnoreCase)) return "Main D (Poignet)";

                if (boneName.Equals("Bip01 L Clavicle", StringComparison.OrdinalIgnoreCase)) return "Clavicule / Épaule G";
                if (boneName.Equals("Bip01 L UpperArm", StringComparison.OrdinalIgnoreCase)) return "Bras G (Humérus)";
                if (boneName.Equals("Bip01 L Forearm", StringComparison.OrdinalIgnoreCase)) return "Avant-bras G (Coude)";
                if (boneName.Equals("Bip01 L Hand", StringComparison.OrdinalIgnoreCase)) return "Main G (Poignet)";
            }

            return boneName;
        }

        private static Color GetCreatureMarkerColor(string name, int idx, int total)
        {
            string l = name.ToLowerInvariant();
            if (l.Contains("head") || l.Contains("jaw") || l.Contains("neck")) return Color.FromArgb(255, 140, 0);
            if (l.Contains("spine") || l.Contains("pelvis") || l.Contains("hips") || l.Contains("tail")) return Color.FromArgb(50, 205, 50);
            if (l.Contains("ponytail1")) return Color.FromArgb(220, 20, 60); // Right arm
            if (l.Contains("ponytail2")) return Color.FromArgb(30, 144, 255); // Left arm
            if (l.Contains(" l ") || l.Contains("left") || l.EndsWith("_l")) return Color.FromArgb(30, 144, 255);
            if (l.Contains(" r ") || l.Contains("right") || l.EndsWith("_r")) return Color.FromArgb(220, 20, 60);

            int cIdx = idx % 6;
            return cIdx switch
            {
                0 => Color.FromArgb(255, 215, 0),
                1 => Color.FromArgb(0, 206, 209),
                2 => Color.FromArgb(218, 112, 214),
                3 => Color.FromArgb(255, 105, 180),
                4 => Color.FromArgb(124, 252, 0),
                _ => Color.FromArgb(255, 160, 122)
            };
        }

        private string? FindMatchingCreatureReference(List<GrannyBone> bones, string? modelPathHint, out string displayName)
        {
            displayName = "Créature";
            if (bones == null || bones.Count == 0) return null;

            string baseDir = !string.IsNullOrEmpty(_basePath) ? _basePath : Granny3DControl.BasePath;
            string[] creatureFolders = new[] { "Animals", "Monsters", "SeaCreatures" };

            var boneNameSet = new HashSet<string>(bones.Select(b => b.Name), StringComparer.OrdinalIgnoreCase);

            // 1. Détection directe si un os a le nom master_<créature>
            foreach (var b in bones)
            {
                if (b.Name.StartsWith("master_", StringComparison.OrdinalIgnoreCase))
                {
                    string clue = b.Name.Substring("master_".Length).Replace("_", "");
                    foreach (var folder in creatureFolders)
                    {
                        string p = Path.Combine(baseDir, folder);
                        if (!Directory.Exists(p)) continue;
                        foreach (var f in Directory.GetFiles(p, "*_Lod2.grn"))
                        {
                            string fnClean = Path.GetFileNameWithoutExtension(f).Replace("_Lod2", "").Replace("_lod2", "").Replace("_", "");
                            if (fnClean.IndexOf(clue, StringComparison.OrdinalIgnoreCase) >= 0 || clue.IndexOf(fnClean, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                var parser = new GrannyFormatParser();
                                if (parser.Load(f) && parser.Bones.Count == bones.Count)
                                {
                                    displayName = Path.GetFileNameWithoutExtension(f).Replace("_Lod2", "").Replace("_lod2", "");
                                    return f;
                                }
                            }
                        }
                    }
                }
            }

            // 2. Détection directe pour les équidés / chevaux
            if (bones.Any(b => b.Name.IndexOf("HorseLink", StringComparison.OrdinalIgnoreCase) >= 0) ||
                (!string.IsNullOrEmpty(modelPathHint) && (modelPathHint.IndexOf("horse", StringComparison.OrdinalIgnoreCase) >= 0 || modelPathHint.IndexOf("cheval", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                string horseCandidate = Path.Combine(baseDir, "Animals", "Equines_Horse_Dappled_Brown_Lod2.grn");
                bool horseNameHint = !string.IsNullOrEmpty(modelPathHint) && (modelPathHint.IndexOf("horse", StringComparison.OrdinalIgnoreCase) >= 0 || modelPathHint.IndexOf("cheval", StringComparison.OrdinalIgnoreCase) >= 0);
                if (File.Exists(horseCandidate))
                {
                    // Ne retenir le cheval que si le squelette correspond VRAIMENT (même nombre d'os et noms communs).
                    // Beaucoup de créatures (Raptalon...) ont un os "HorseLink" sans être un cheval.
                    var hp = new GrannyFormatParser();
                    if (hp.Load(horseCandidate) && hp.Bones.Count == bones.Count &&
                        hp.Bones.Count(pb => boneNameSet.Contains(pb.Name)) >= bones.Count * 0.8)
                    {
                        displayName = "Equines_Horse";
                        return horseCandidate;
                    }
                }
            }

            // 3. Recherche dans les dossiers de créatures par nombre d'os et correspondance des noms
            string? bestMatch = null;
            int bestMatchedBoneNames = 0;
            string bestDisplayName = "Créature";

            foreach (var folder in creatureFolders)
            {
                string p = Path.Combine(baseDir, folder);
                if (!Directory.Exists(p)) continue;

                foreach (var f in Directory.GetFiles(p, "*_Lod2.grn"))
                {
                    var parser = new GrannyFormatParser();
                    if (parser.Load(f) && parser.Bones.Count == bones.Count)
                    {
                        int matchCount = parser.Bones.Count(pb => boneNameSet.Contains(pb.Name));
                        if (matchCount > bestMatchedBoneNames && matchCount >= (bones.Count / 2))
                        {
                            bestMatchedBoneNames = matchCount;
                            bestMatch = f;
                            bestDisplayName = Path.GetFileNameWithoutExtension(f).Replace("_Lod2", "").Replace("_lod2", "");
                            if (matchCount == bones.Count) break;
                        }
                    }
                }
                if (bestMatchedBoneNames == bones.Count) break;
            }

            if (bestMatch != null)
            {
                displayName = bestDisplayName;
                return bestMatch;
            }

            return null;
        }

        private static float GetBonesExtent(IEnumerable<GrannyBone> bones)
        {
            Vector3 mn = new Vector3(float.MaxValue), mx = new Vector3(float.MinValue);
            bool any = false;
            foreach (var b in bones)
            {
                if (Math.Abs(b.InverseBindMatrix.Determinant) <= 1e-12f) continue;
                var p = Matrix4.Invert(b.InverseBindMatrix).Row3.Xyz;
                mn = Vector3.ComponentMin(mn, p);
                mx = Vector3.ComponentMax(mx, p);
                any = true;
            }
            if (!any) return 0f;
            var d = mx - mn;
            return Math.Max(d.X, Math.Max(d.Y, d.Z));
        }

        private void ApplyExistingRig(List<GrannyBone> bones, string? modelPathHint = null)
        {
            if (bones == null || bones.Count == 0) return;

            for (int i = 0; i < bones.Count; i++) bones[i].Id = i;
            _liveOriginalBones = new List<GrannyBone>(bones);
            _hasManualSkinWeights = true;
            _hasImportedRig = true;
            if (chkForceAutoSkin != null) chkForceAutoSkin.Checked = false;

            // Détection stricte créature vs humain :
            // Les monstres UO (Ratman, Orc, Gargouille, Démon, Lézard...) ont souvent Bip01 et Finger1,
            // mais ce sont des créatures qui possèdent leurs propres os (Queue, Mâchoire, Ailes, etc.)
            // et leurs propres animations. Ne JAMAIS les forcer en H_Male !
            bool isCreatureModel = false;
            if (!string.IsNullOrEmpty(modelPathHint))
            {
                if (modelPathHint.IndexOf("Monsters", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    modelPathHint.IndexOf("Animals", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    modelPathHint.IndexOf("SeaCreatures", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    modelPathHint.IndexOf("Rat_Race", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    modelPathHint.IndexOf("Ratman", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    modelPathHint.IndexOf("Lizard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    modelPathHint.IndexOf("Gargoyle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    modelPathHint.IndexOf("Orc", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    isCreatureModel = true;
                }
            }

            if (bones.Any(b => !string.IsNullOrEmpty(b.Name) && b.Name.StartsWith("master_", StringComparison.OrdinalIgnoreCase) &&
                               !b.Name.Equals("master_h_male", StringComparison.OrdinalIgnoreCase) &&
                               !b.Name.Equals("master_h_female", StringComparison.OrdinalIgnoreCase)))
            {
                isCreatureModel = true;
            }

            if (bones.Any(b => !string.IsNullOrEmpty(b.Name) &&
                               (b.Name.StartsWith("Jaw_", StringComparison.OrdinalIgnoreCase) ||
                                (b.Name.IndexOf("Tail", StringComparison.OrdinalIgnoreCase) >= 0 && b.Name.IndexOf("Ponytail", StringComparison.OrdinalIgnoreCase) < 0) ||
                                b.Name.IndexOf("Wing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                b.Name.IndexOf("Tentacle", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                isCreatureModel = true;
            }

            // Est-ce un squelette bipède humain classique (43 os UO ou avatar Mixamo pur) ?
            bool isHumanBiped = !isCreatureModel &&
                                (bones.Count == 43 || (bones.Count >= 20 && bones.Any(b => b.Name.IndexOf("Finger1", StringComparison.OrdinalIgnoreCase) >= 0))) &&
                                bones.Any(b => b.Name.IndexOf("Bip01", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("mixamorig", StringComparison.OrdinalIgnoreCase) >= 0);

            if (isHumanBiped && GetBonesExtent(bones) > 20f)
                isHumanBiped = false;

            if (isHumanBiped)
            {
                bool isFemale = (!string.IsNullOrEmpty(modelPathHint) && modelPathHint.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                bones.Any(b => b.Name.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0);

                string maleRef = Path.Combine(_basePath, "Humans", "H_Male_Lod2.grn");
                string femaleRef = Path.Combine(_basePath, "Humans", "H_Female_Lod2.grn");
                if (!File.Exists(maleRef)) maleRef = Path.Combine(Granny3DControl.BasePath, "Humans", "H_Male_Lod2.grn");
                if (!File.Exists(femaleRef)) femaleRef = Path.Combine(Granny3DControl.BasePath, "Humans", "H_Female_Lod2.grn");

                _refPath = isFemale && File.Exists(femaleRef) ? femaleRef : maleRef;
                _isInternalSkeletonSwitch = true;
                try
                {
                    if (isFemale) rbFemale.Checked = true;
                    else rbMale.Checked = true;
                    lblSkeletonName.Text = $"Squelette actif : {(isFemale ? "Femme" : "Homme")} ({bones.Count} os)";
                }
                finally
                {
                    _isInternalSkeletonSwitch = false;
                }

                LoadReferenceBones();
                InitializeDefaultMarkers();
                InitMarkersFromLiveBones(bones);
            }
            else
            {
                // Squelette de créature (Cheval, Animal, Monstre, Créature marine, Custom...)
                // Une armure / partie humaine (H_Male_*/H_Female_*, master_h_male/master_h_female)
                // partage les noms d'os Bip01 avec certaines créatures (Golem...) mais n'en est
                // PAS une : ne pas l'apparier, sinon la mauvaise référence + échelle cassent l'animation.
                bool isHumanPart = (!string.IsNullOrEmpty(modelPathHint) &&
                                    (modelPathHint.IndexOf("H_Male", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     modelPathHint.IndexOf("H_Female", StringComparison.OrdinalIgnoreCase) >= 0)) ||
                                   bones.Any(b => b.Name != null &&
                                    (b.Name.StartsWith("master_h_male", StringComparison.OrdinalIgnoreCase) ||
                                     b.Name.StartsWith("master_h_female", StringComparison.OrdinalIgnoreCase)));

                string creatureName = "Créature";
                string? matchedRef = isHumanPart ? null : FindMatchingCreatureReference(bones, modelPathHint, out creatureName);
                if (!string.IsNullOrEmpty(matchedRef) && File.Exists(matchedRef))
                {
                    _refPath = matchedRef;
                    _customSkeletonPath = matchedRef;
                    _customSkeletonName = creatureName;
                    LoadReferenceBones();
                }
                else
                {
                    _refPath = modelPathHint ?? string.Empty;
                    _customSkeletonPath = _refPath;
                    _customSkeletonName = !string.IsNullOrEmpty(modelPathHint) ? Path.GetFileNameWithoutExtension(modelPathHint) : "Créature";
                    _refBones = new List<GrannyBone>(bones);
                }

                _isInternalSkeletonSwitch = true;
                try
                {
                    rbCustom.Checked = true;
                    rbCustom.Text = $"Créature : {_customSkeletonName}";
                    lblSkeletonName.Text = $"Squelette actif : {_customSkeletonName} ({bones.Count} os)";
                }
                finally
                {
                    _isInternalSkeletonSwitch = false;
                }

                InitializeMarkersFromCreatureBones(bones);
            }

            if (_previewModel == null)
            {
                _previewModel = new GrannyModelFile
                {
                    Name = !string.IsNullOrEmpty(_currentModelPath) ? Path.GetFileNameWithoutExtension(_currentModelPath) : "CustomRigModel",
                    Bones = new List<GrannyBone>()
                };
            }
            _previewModel.Bones = new List<GrannyBone>();
            for (int i = 0; i < bones.Count; i++)
            {
                var b = bones[i];
                _previewModel.Bones.Add(new GrannyBone
                {
                    Id = i,
                    ParentId = b.ParentId,
                    Name = b.Name,
                    LocalPosition = b.LocalPosition,
                    LocalRotation = b.LocalRotation,
                    LocalScaleShear = b.LocalScaleShear,
                    InverseBindMatrix = b.InverseBindMatrix
                });
            }

            PopulateTestAnimations();
        }

        private void LoadReferenceBones()
        {
            try
            {
                if (File.Exists(_refPath))
                {
                    if (_refPath.EndsWith(".char", StringComparison.OrdinalIgnoreCase))
                    {
                        var charModel = GrannyModelFile.Load(_refPath);
                        if (charModel?.Bones != null && charModel.Bones.Count > 0)
                        {
                            _refBones = new List<GrannyBone>(charModel.Bones);
                            return;
                        }
                    }
                    else
                    {
                        var parser = new GrannyFormatParser();
                        if (parser.Load(_refPath) && parser.Bones.Count > 0)
                        {
                            _refBones = new List<GrannyBone>(parser.Bones);
                            return;
                        }
                    }
                }
            }
            catch { }

            // Fallback bones if reference file is missing
            if (_refBones.Count == 0)
            {
                int id = 0;
                foreach (var m in _markers)
                {
                    _refBones.Add(new GrannyBone
                    {
                        Id = id++,
                        ParentId = -1,
                        Name = m.BoneName,
                        LocalPosition = m.Position,
                        LocalRotation = OpenTK.Mathematics.Quaternion.Identity,
                        InverseBindMatrix = Matrix4.Invert(Matrix4.CreateTranslation(m.Position))
                    });
                }
            }
        }

        private void PopulateTestAnimations()
        {
            cbAnimTest.Items.Clear();

            // 0. T-Pose Humaine de référence (H_Male)
            var tposeAnim = CreateHumanTPoseAnimation();
            if (tposeAnim != null)
            {
                cbAnimTest.Items.Add(new AnimTestItem
                {
                    DisplayName = "🧍 [Pose de référence] T-Pose Humaine (H_Male)",
                    PreloadedAnim = tposeAnim
                });
            }

            // 1. Current active animation from UoFiddler preview if available
            if (_activeSceneAnim != null)
            {
                string activeName = !string.IsNullOrEmpty(_activeSceneAnimPath) ? Path.GetFileNameWithoutExtension(_activeSceneAnimPath) : "Animation en cours";
                cbAnimTest.Items.Add(new AnimTestItem
                {
                    DisplayName = $"⭐ [Action active UO] {activeName}",
                    FilePath = _activeSceneAnimPath,
                    PreloadedAnim = _activeSceneAnim
                });
            }

            // 2. Embedded animation clips from the source FBX file if any
            if (!string.IsNullOrEmpty(_currentModelPath) && File.Exists(_currentModelPath) && Path.GetExtension(_currentModelPath).Equals(".fbx", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var aCtx = new AssimpContext();
                    var aScene = aCtx.ImportFile(_currentModelPath, PostProcessSteps.None);
                    if (aScene != null && aScene.AnimationCount > 0)
                    {
                        var bonesForRetarget = (_previewModel != null && _previewModel.Bones.Count > 0) ? _previewModel.Bones : _refBones;
                        for (int ai = 0; ai < aScene.AnimationCount; ai++)
                        {
                            var clip = aScene.Animations[ai];
                            string clipName = !string.IsNullOrEmpty(clip.Name) ? clip.Name : $"Clip_{ai + 1}";
                            if (bonesForRetarget != null && MixamoRetarget.TryImport(_currentModelPath, bonesForRetarget, clipName, out var fbxAnim, out _, ai) && fbxAnim != null)
                            {
                                cbAnimTest.Items.Add(new AnimTestItem
                                {
                                    DisplayName = $"🎬 [Action FBX] {clipName}",
                                    FilePath = _currentModelPath,
                                    PreloadedAnim = fbxAnim,
                                    FbxAnimIndex = ai
                                });
                            }
                        }
                    }
                }
                catch { }
            }

            // 3. User imported actions (*.anim and custom *.grn) from _outFolder, Others, and model directory
            var animFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(_outFolder) && Directory.Exists(_outFolder)) animFolders.Add(_outFolder);
            string othersDir = Path.Combine(_basePath, "Others");
            if (!Directory.Exists(othersDir)) othersDir = @"d:\Games\sphere\PROGRAMMES\3D_UO\Models\Others";
            if (Directory.Exists(othersDir)) animFolders.Add(othersDir);
            if (!string.IsNullOrEmpty(_currentModelPath))
            {
                string? mDir = Path.GetDirectoryName(_currentModelPath);
                if (!string.IsNullOrEmpty(mDir) && Directory.Exists(mDir)) animFolders.Add(mDir);
            }

            foreach (var dir in animFolders)
            {
                try
                {
                    foreach (var af in Directory.GetFiles(dir, "*.anim"))
                    {
                        string afn = Path.GetFileName(af);
                        cbAnimTest.Items.Add(new AnimTestItem
                        {
                            DisplayName = $"📁 [Action importée] {afn}",
                            FilePath = af
                        });
                    }
                }
                catch { }
            }

            // 4. Standard UO Animations (Humans or Custom Creature)
            if (rbFemale.Checked || rbMale.Checked)
            {
                string humansDir = Path.Combine(_basePath, "Humans");
                if (!Directory.Exists(humansDir)) humansDir = @"d:\Games\sphere\PROGRAMMES\3D_UO\Models\Humans";

                if (Directory.Exists(humansDir))
                {
                    var files = Directory.GetFiles(humansDir, "*.grn")
                        .Select(Path.GetFileName)
                        .Where(fn => fn != null &&
                                     !fn.EndsWith("_Lod2.grn", StringComparison.OrdinalIgnoreCase) &&
                                     !fn.EndsWith("_Lod1.grn", StringComparison.OrdinalIgnoreCase) &&
                                     !fn.EndsWith("_Lod0.grn", StringComparison.OrdinalIgnoreCase) &&
                                     !fn.StartsWith("Character_", StringComparison.OrdinalIgnoreCase) &&
                                     !fn.StartsWith("Counselor_", StringComparison.OrdinalIgnoreCase) &&
                                     !fn.StartsWith("Dawn_Girl_", StringComparison.OrdinalIgnoreCase) &&
                                     !fn.StartsWith("H_Male_Lod", StringComparison.OrdinalIgnoreCase) &&
                                     !fn.StartsWith("H_Female_Lod", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(fn => fn)
                        .ToList();

                    foreach (var f in files)
                    {
                        bool hasFingers = HasFingerMotionAnim(f);
                        string displayName = hasFingers ? $"✨ {f} [Doigts animés]" : f;
                        cbAnimTest.Items.Add(new AnimTestItem
                        {
                            DisplayName = displayName,
                            FilePath = Path.Combine(humansDir, f)
                        });
                    }
                }
            }
            else
            {
                // Custom creature animations (e.g. Centaurs_centaur, Monsters, Animals, etc.)
                string creatureFolder = string.Empty;
                string refFn = string.Empty;

                if (!string.IsNullOrEmpty(_customSkeletonPath) && File.Exists(_customSkeletonPath) && !_customSkeletonPath.EndsWith(".char", StringComparison.OrdinalIgnoreCase))
                {
                    creatureFolder = Path.GetDirectoryName(_customSkeletonPath) ?? string.Empty;
                    refFn = Path.GetFileNameWithoutExtension(_customSkeletonPath);
                }
                else if (!string.IsNullOrEmpty(_refPath) && File.Exists(_refPath) && !_refPath.EndsWith(".char", StringComparison.OrdinalIgnoreCase))
                {
                    creatureFolder = Path.GetDirectoryName(_refPath) ?? string.Empty;
                    refFn = Path.GetFileNameWithoutExtension(_refPath);
                }

                if (!string.IsNullOrEmpty(creatureFolder) && Directory.Exists(creatureFolder))
                {
                    string cleanName = refFn;
                    int lodPos = cleanName.IndexOf("_Lod", StringComparison.OrdinalIgnoreCase);
                    if (lodPos < 0) lodPos = cleanName.IndexOf("_lod", StringComparison.OrdinalIgnoreCase);
                    if (lodPos >= 0) cleanName = cleanName.Substring(0, lodPos);

                    try
                    {
                        var grnFiles = Directory.GetFiles(creatureFolder, "*.grn")
                            .Select(Path.GetFileName)
                            .Where(fn => fn != null &&
                                         !fn.EndsWith("_Lod2.grn", StringComparison.OrdinalIgnoreCase) &&
                                         !fn.EndsWith("_Lod1.grn", StringComparison.OrdinalIgnoreCase) &&
                                         !fn.EndsWith("_Lod0.grn", StringComparison.OrdinalIgnoreCase) &&
                                         !fn.EndsWith("_lod2.grn", StringComparison.OrdinalIgnoreCase) &&
                                         !fn.EndsWith("_lod1.grn", StringComparison.OrdinalIgnoreCase) &&
                                         !fn.EndsWith("_lod0.grn", StringComparison.OrdinalIgnoreCase) &&
                                         fn.StartsWith(cleanName, StringComparison.OrdinalIgnoreCase))
                            .OrderBy(fn => fn)
                            .ToList();

                        foreach (var f in grnFiles)
                        {
                            cbAnimTest.Items.Add(new AnimTestItem
                            {
                                DisplayName = $"🐾 [{cleanName}] {f}",
                                FilePath = Path.Combine(creatureFolder, f)
                            });
                        }
                    }
                    catch { }
                }

                // Si la créature possède un squelette bipède (Bip01), ajouter également toutes les actions humaines compatibles !
                var activeBones = _previewModel?.Bones ?? _refBones;
                if (activeBones != null && activeBones.Any(b => b.Name.IndexOf("Bip01", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    string humansDir = Path.Combine(_basePath, "Humans");
                    if (!Directory.Exists(humansDir)) humansDir = Path.Combine(Granny3DControl.BasePath, "Humans");
                    if (Directory.Exists(humansDir))
                    {
                        try
                        {
                            var hFiles = Directory.GetFiles(humansDir, "*.grn")
                                .Select(Path.GetFileName)
                                .Where(fn => fn != null &&
                                             !fn.EndsWith("_Lod2.grn", StringComparison.OrdinalIgnoreCase) &&
                                             !fn.EndsWith("_Lod1.grn", StringComparison.OrdinalIgnoreCase) &&
                                             !fn.EndsWith("_Lod0.grn", StringComparison.OrdinalIgnoreCase) &&
                                             !fn.StartsWith("Character_", StringComparison.OrdinalIgnoreCase) &&
                                             !fn.StartsWith("Counselor_", StringComparison.OrdinalIgnoreCase) &&
                                             !fn.StartsWith("Dawn_Girl_", StringComparison.OrdinalIgnoreCase) &&
                                             !fn.StartsWith("H_Male_Lod", StringComparison.OrdinalIgnoreCase) &&
                                             !fn.StartsWith("H_Female_Lod", StringComparison.OrdinalIgnoreCase))
                                .OrderBy(fn => fn)
                                .ToList();

                            foreach (var f in hFiles)
                            {
                                bool hasFingers = HasFingerMotionAnim(f);
                                string displayName = hasFingers ? $"🚶 [Humain UO] {f} [Doigts animés]" : $"🚶 [Humain UO] {f}";
                                cbAnimTest.Items.Add(new AnimTestItem
                                {
                                    DisplayName = displayName,
                                    FilePath = Path.Combine(humansDir, f)
                                });
                            }
                        }
                        catch { }
                    }
                }
            }

            // Select default animation
            int defaultIdx = -1;
            for (int i = 0; i < cbAnimTest.Items.Count; i++)
            {
                if (cbAnimTest.Items[i] is AnimTestItem item && (item.DisplayName.StartsWith("⭐") || item.DisplayName.StartsWith("🎬")))
                {
                    defaultIdx = i;
                    break;
                }
            }
            if (defaultIdx < 0 && (rbFemale.Checked || rbMale.Checked))
            {
                string prefix = rbFemale.Checked ? "H_Female_" : "H_Male_";
                string walkTarget = prefix + "Walk_01.grn";
                for (int i = 0; i < cbAnimTest.Items.Count; i++)
                {
                    if (cbAnimTest.Items[i] is AnimTestItem item && item.DisplayName.IndexOf(walkTarget, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        defaultIdx = i;
                        break;
                    }
                }
            }
            if (defaultIdx < 0)
            {
                string[] targets = { "Walk", "Run", "Idle", "Attack1", "Attack", "Die" };
                foreach (var t in targets)
                {
                    for (int i = 0; i < cbAnimTest.Items.Count; i++)
                    {
                        if (cbAnimTest.Items[i] is AnimTestItem item && item.DisplayName.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            defaultIdx = i;
                            break;
                        }
                    }
                    if (defaultIdx >= 0) break;
                }
            }

            if (defaultIdx >= 0)
                cbAnimTest.SelectedIndex = defaultIdx;
            else if (cbAnimTest.Items.Count > 0)
                cbAnimTest.SelectedIndex = 0;

            LoadSelectedTestAnimation();
        }

        private static bool HasFingerMotionAnim(string fn)
        {
            if (string.IsNullOrEmpty(fn)) return false;
            return fn.IndexOf("Victory", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fn.IndexOf("Wave", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fn.IndexOf("Spell_Summon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fn.IndexOf("What!", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fn.IndexOf("Blow_Kiss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fn.IndexOf("Up_Yours", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fn.IndexOf("Attackcrossbow", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void LoadSelectedTestAnimation()
        {
            if (cbAnimTest.SelectedItem is AnimTestItem item)
            {
                if (item.PreloadedAnim != null)
                {
                    _testAnim = item.PreloadedAnim;
                    if (_isAnimTesting)
                    {
                        tbAnimScrub.Value = 0;
                        _animTime = 0f;
                        ApplyAnimationPose(0f);
                        glControl.Invalidate();
                    }
                    return;
                }

                if (!string.IsNullOrEmpty(item.FilePath) && File.Exists(item.FilePath))
                {
                    string ext = Path.GetExtension(item.FilePath).ToLowerInvariant();
                    if (ext == ".anim")
                    {
                        _testAnim = GrannyAnimFile.Load(item.FilePath);
                    }
                    else if (ext == ".grn")
                    {
                        var parser = new GrannyFormatParser();
                        if (parser.Load(item.FilePath) && parser.Animation != null)
                            _testAnim = parser.Animation;
                    }
                    else if (ext == ".fbx")
                    {
                        var bonesForRetarget = (_previewModel != null && _previewModel.Bones.Count > 0) ? _previewModel.Bones : _refBones;
                        if (bonesForRetarget != null && MixamoRetarget.TryImport(item.FilePath, bonesForRetarget, Path.GetFileNameWithoutExtension(item.FilePath), out var anim, out _, item.FbxAnimIndex))
                        {
                            _testAnim = anim;
                        }
                    }

                    if (_testAnim != null)
                    {
                        if (_isAnimTesting)
                        {
                            tbAnimScrub.Value = 0;
                            _animTime = 0f;
                            ApplyAnimationPose(0f);
                            glControl.Invalidate();
                        }
                    }
                }
            }
        }

        private void PromptImportTestAnimation()
        {
            using var ofd = new OpenFileDialog
            {
                Title = Localization.Tr("rig_dlg_choose_anim", "Choisir une Action / Animation pour tester le Rig"),
                Filter = "Toutes les Animations (*.anim;*.grn;*.fbx)|*.anim;*.grn;*.fbx|Animations Retarget UO (*.anim)|*.anim|Animations Granny UO (*.grn)|*.grn|Animations FBX (*.fbx)|*.fbx|Tous les fichiers (*.*)|*.*",
                InitialDirectory = Directory.Exists(_outFolder) ? _outFolder : _basePath
            };

            if (ofd.ShowDialog(this) != DialogResult.OK) return;

            string path = ofd.FileName;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            GrannyAnimation? loadedAnim = null;

            if (ext == ".anim")
            {
                loadedAnim = GrannyAnimFile.Load(path);
            }
            else if (ext == ".grn")
            {
                var parser = new GrannyFormatParser();
                if (parser.Load(path) && parser.Animation != null)
                    loadedAnim = parser.Animation;
            }
            else if (ext == ".fbx")
            {
                if (_refBones == null || _refBones.Count == 0) LoadReferenceBones();
                var bonesForRetarget = (_previewModel != null && _previewModel.Bones.Count > 0) ? _previewModel.Bones : _refBones;
                string? err = null;
                if (bonesForRetarget != null && MixamoRetarget.TryImport(path, bonesForRetarget, Path.GetFileNameWithoutExtension(path), out var anim, out err))
                {
                    loadedAnim = anim;
                }
                else
                {
                    MessageBox.Show("Impossible de retargeter l'animation FBX : " + (err ?? "erreur inconnue"), "Erreur Animation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }

            if (loadedAnim != null)
            {
                var item = new AnimTestItem
                {
                    DisplayName = $"📂 [Action importée] {Path.GetFileName(path)}",
                    FilePath = path,
                    PreloadedAnim = loadedAnim
                };
                cbAnimTest.Items.Insert(0, item);
                cbAnimTest.SelectedIndex = 0;
                if (!_isPlayingAnim) TogglePlayAnimation();
            }
            else
            {
                MessageBox.Show("Aucune piste d'animation trouvée dans ce fichier.", "Animation", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void TogglePlayAnimation()
        {
            if (_testAnim == null)
            {
                LoadSelectedTestAnimation();
                if (_testAnim == null)
                {
                    MessageBox.Show("Veuillez sélectionner une animation UO valide.", "Test Animation", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }

            EnsurePreviewModel();

            if (_animTimer == null)
            {
                _animTimer = new System.Windows.Forms.Timer { Interval = 16 }; // ~60 FPS
                _animTimer.Tick += (s, e) =>
                {
                    if (_testAnim != null && _isPlayingAnim && _testAnim.Duration > 0)
                    {
                        _animTime += 0.016f;
                        if (_animTime > _testAnim.Duration) _animTime %= _testAnim.Duration;
                        tbAnimScrub.Value = (int)MathHelper.Clamp((_animTime / _testAnim.Duration) * 1000f, 0, 1000);
                        ApplyAnimationPose(_animTime);
                        glControl.Invalidate();
                    }
                };
            }

            _isPlayingAnim = !_isPlayingAnim;
            if (_isPlayingAnim) _isAnimTesting = true;
            btnPlayAnim.Text = _isPlayingAnim ? "⏸ Pause" : (_isAnimTesting ? "▶ Reprendre" : "▶ Lancer le Test");
            btnPlayAnim.BackColor = _isPlayingAnim ? Color.FromArgb(120, 30, 30) : Color.FromArgb(80, 40, 110);
            if (_isPlayingAnim)
            {
                ApplyAnimationPose(_animTime);
                _animTimer.Start();
                glControl.Invalidate();
            }
            else
            {
                _animTimer.Stop();
            }
        }

        private void StopAnimation()
        {
            _isPlayingAnim = false;
            _isAnimTesting = false;
            _animTimer?.Stop();
            btnPlayAnim.Text = "▶ Lancer le Test";
            btnPlayAnim.BackColor = Color.FromArgb(80, 40, 110);
            _animTime = 0f;
            tbAnimScrub.Value = 0;
            if (tbFingerFlex != null) tbFingerFlex.Value = 0;
            _fingerFlexAmount = 0f;
            if (lblFingerFlex != null) lblFingerFlex.Text = "✋ Test Flexion Doigts / Poing : 0%";
            _boneWorldMatrices = null;
            _animBaseVertices = null;

            // Re-upload rest pose interleaved buffer
            if (_interleaved != null) UploadMeshToGl();
            glControl.Invalidate();
        }

        private GrannyAnimation? CreateHumanTPoseAnimation()
        {
            string? maleRef = null;
            string p1 = Path.Combine(_basePath, "Humans", "H_Male_Lod2.grn");
            string p2 = Path.Combine(Granny3DControl.BasePath ?? "", "Humans", "H_Male_Lod2.grn");
            string p3 = @"d:\Games\sphere\PROGRAMMES\3D_UO\Models\Humans\H_Male_Lod2.grn";
            string p4 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "H_Male_Lod2.grn");
            if (File.Exists(p1)) maleRef = p1;
            else if (File.Exists(p2)) maleRef = p2;
            else if (File.Exists(p3)) maleRef = p3;
            else if (File.Exists(p4)) maleRef = p4;

            if (string.IsNullOrEmpty(maleRef) || !File.Exists(maleRef)) return null;

            var humanBones = LoadBonesFromFile(maleRef);
            if (humanBones == null || humanBones.Count == 0) return null;

            var targetBones = (_previewModel != null && _previewModel.Bones.Count > 0) ? _previewModel.Bones : _refBones;
            if (targetBones == null || targetBones.Count == 0) return null;

            var anim = new GrannyAnimation
            {
                Name = "T-Pose Humaine (H_Male)",
                Duration = 0.1f,
                Tracks = new List<GrannyTrack>()
            };

            foreach (var b in targetBones)
            {
                var hb = humanBones.FirstOrDefault(h => h.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase));
                OpenTK.Mathematics.Quaternion rot = (hb != null) ? hb.LocalRotation : b.LocalRotation;
                Vector3 pos = b.LocalPosition;

                anim.Tracks.Add(new GrannyTrack
                {
                    Name = b.Name,
                    Rot = new[] { rot },
                    Pos = new[] { pos }
                });
            }

            anim.TracksByName = anim.Tracks.ToDictionary(t => t.Name, t => t, StringComparer.OrdinalIgnoreCase);
            return anim;
        }

        private void ApplyHumanTPose()
        {
            EnsurePreviewModel();
            if (_previewModel == null || _previewModel.Bones.Count == 0) return;

            var anim = CreateHumanTPoseAnimation();
            if (anim == null)
            {
                MessageBox.Show("Impossible de charger le squelette de référence H_Male pour la T-Pose.", "T-Pose Humaine", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _testAnim = anim;
            _isPlayingAnim = false;
            _isAnimTesting = true;
            _animTimer?.Stop();
            btnPlayAnim.Text = "▶ Lancer le Test";
            btnPlayAnim.BackColor = Color.FromArgb(80, 40, 110);
            _animTime = 0f;
            tbAnimScrub.Value = 0;

            ApplyAnimationPose(0f);
            glControl.Invalidate();

            if (lblFingerFlex != null)
            {
                lblFingerFlex.Text = "🧍 Modèle posé en T-Pose Humaine (H_Male) ! Cliquez sur '📸 Figer la pose' pour enregistrer.";
            }
        }

        private void FreezeCurrentAnimatedPose()
        {
            if (_animBaseVertices == null || _boneWorldMatrices == null || _previewModel == null || _previewModel.Bones.Count == 0)
            {
                MessageBox.Show("Aucune pose animée n'est active actuellement.\n\nVeuillez d'abord cliquer sur '🧍 Poser en T-Pose Humaine' ou lancer/pauser une animation UO.", "Figer la pose", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var res = MessageBox.Show(
                "Voulez-vous figer la pose actuelle comme NOUVELLE pose de repos permanente du modèle ?\n\n" +
                "• La géométrie déformée deviendra la géométrie de repos permanente du modèle.\n" +
                "• Les matrices de liaison (InverseBindMatrix) de tous les os seront recalculées sur cette pose.\n" +
                "• Les marqueurs de squelette seront mis à jour sur leurs nouvelles positions.\n" +
                "• Les os spécifiques (queue, mâchoire, etc.) conservent leurs attaches naturelles.\n\n" +
                "Continuer ?",
                "📸 Figer la pose",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;

            PushUndoState("Figer la pose animée comme pose de repos");

            int nb = _previewModel.Bones.Count;

            // 1. Appliquer les sommets déformés comme nouvelle géométrie de base
            _baseVertices = (Vector3[])_animBaseVertices.Clone();

            // 2. Mettre à jour les parts du modèle
            if (_modelParts != null && _modelParts.Count > 0)
            {
                int vOffset = 0;
                foreach (var part in _modelParts)
                {
                    int pCount = part.Vertices.Length;
                    if (vOffset + pCount <= _baseVertices.Length)
                    {
                        var newPartVerts = new Vector3[pCount];
                        Array.Copy(_baseVertices, vOffset, newPartVerts, 0, pCount);
                        part.Vertices = newPartVerts;

                        if (part.Indices != null && part.Indices.Length >= 3)
                        {
                            part.Normals = ComputeNormals(newPartVerts, part.Indices);
                        }
                    }
                    vOffset += pCount;
                }

                var allNorms = new List<Vector3>();
                foreach (var p in _modelParts)
                {
                    if (p.Normals != null) allNorms.AddRange(p.Normals);
                    else allNorms.AddRange(Enumerable.Repeat(Vector3.UnitZ, p.Vertices.Length));
                }
                _baseNormals = allNorms.ToArray();
            }
            else if (_indices != null && _indices.Length >= 3)
            {
                _baseNormals = ComputeNormals(_baseVertices, _indices);
            }

            // 3. Mettre à jour les os du modèle et les marqueurs sur _boneWorldMatrices
            for (int i = 0; i < nb; i++)
            {
                var w = _boneWorldMatrices[i];
                if (i < _markers.Count)
                {
                    _markers[i].Position = w.Row3.Xyz;
                    _markers[i].RotationDegrees = Vector3.Zero;
                    _markers[i].IsSnapped = false;
                }

                if (Math.Abs(w.Determinant) > 1e-5f)
                    _previewModel.Bones[i].InverseBindMatrix = Matrix4.Invert(w);

                int p = GetParentIndex(_previewModel.Bones, i);
                if (p >= 0 && p < nb && p != i)
                {
                    var wp = _boneWorldMatrices[p];
                    if (Math.Abs(wp.Determinant) > 1e-5f)
                    {
                        Matrix4 localMat = w * Matrix4.Invert(wp);
                        _previewModel.Bones[i].LocalPosition = localMat.Row3.Xyz;
                        _previewModel.Bones[i].LocalRotation = localMat.ExtractRotation();
                    }
                    else
                    {
                        _previewModel.Bones[i].LocalPosition = w.Row3.Xyz;
                        _previewModel.Bones[i].LocalRotation = w.ExtractRotation();
                    }
                }
                else
                {
                    _previewModel.Bones[i].LocalPosition = w.Row3.Xyz;
                    _previewModel.Bones[i].LocalRotation = w.ExtractRotation();
                }

                if (_refBones != null && i < _refBones.Count && string.Equals(_refBones[i].Name, _previewModel.Bones[i].Name, StringComparison.OrdinalIgnoreCase))
                {
                    _refBones[i].LocalPosition = _previewModel.Bones[i].LocalPosition;
                    _refBones[i].LocalRotation = _previewModel.Bones[i].LocalRotation;
                    _refBones[i].InverseBindMatrix = _previewModel.Bones[i].InverseBindMatrix;
                }
            }

            // 4. Capturer le nouveau snapshot de repos
            _unadaptedBaseVertices = (Vector3[])_baseVertices.Clone();
            _unadaptedBaseNormals = _baseNormals != null ? (Vector3[])_baseNormals.Clone() : null;
            _sourceMarkerPositions = _markers.Select(m => m.Position).ToArray();

            _sourceBoneWorld = new Matrix4[nb];
            _sourceInvBind = new Matrix4[nb];
            for (int i = 0; i < nb; i++)
            {
                _sourceInvBind[i] = _previewModel.Bones[i].InverseBindMatrix;
                if (Math.Abs(_sourceInvBind[i].Determinant) > 1e-5f)
                    _sourceBoneWorld[i] = Matrix4.Invert(_sourceInvBind[i]);
                else
                    _sourceBoneWorld[i] = Matrix4.Identity;
            }

            // 5. Arrêter le mode d'animation et réinitialiser les buffers animés
            _isPlayingAnim = false;
            _isAnimTesting = false;
            _animTimer?.Stop();
            btnPlayAnim.Text = "▶ Lancer le Test";
            btnPlayAnim.BackColor = Color.FromArgb(80, 40, 110);
            _animTime = 0f;
            tbAnimScrub.Value = 0;
            _boneWorldMatrices = null;
            _animBaseVertices = null;

            // 6. Ré-uploader le maillage au repos dans les buffers OpenGL
            UploadMeshToGl();
            UpdateNudValues();
            glControl.Invalidate();

            if (lblFingerFlex != null)
            {
                lblFingerFlex.Text = "✅ Pose de repos figée avec succès en T-Pose permanente !";
            }

            MessageBox.Show(
                "✅ Pose figée avec succès !\n\n" +
                "Le modèle est maintenant dans sa nouvelle posture de repos permanente.\n" +
                "Tous les os ont été recalibrés. Vous pouvez ajuster les os restants (mâchoire, queue) à votre convenance.",
                "Pose figée",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private static Vector3[] ComputeNormals(Vector3[] verts, int[] indices)
        {
            var normals = new Vector3[verts.Length];
            for (int i = 0; i < indices.Length - 2; i += 3)
            {
                int i0 = indices[i];
                int i1 = indices[i + 1];
                int i2 = indices[i + 2];
                if (i0 < verts.Length && i1 < verts.Length && i2 < verts.Length)
                {
                    Vector3 v0 = verts[i0];
                    Vector3 v1 = verts[i1];
                    Vector3 v2 = verts[i2];
                    Vector3 faceNormal = Vector3.Cross(v1 - v0, v2 - v0);
                    normals[i0] += faceNormal;
                    normals[i1] += faceNormal;
                    normals[i2] += faceNormal;
                }
            }
            for (int i = 0; i < normals.Length; i++)
            {
                if (normals[i].LengthSquared > 1e-6f)
                    normals[i].Normalize();
                else
                    normals[i] = Vector3.UnitZ;
            }
            return normals;
        }

        private static int GetParentIndex(IList<GrannyBone> bones, int i)
        {
            if (bones == null || i < 0 || i >= bones.Count) return -1;
            int p = bones[i].ParentId;
            if (p < 0 || p == i) return -1;
            if (p < bones.Count) return p;
            for (int k = 0; k < bones.Count; k++)
            {
                if (bones[k].Id == p && k != i) return k;
            }
            return -1;
        }

        private static bool TrackPositionVaries(GrannyTrack? tr, float eps = 0.002f)
        {
            if (tr?.Pos == null || tr.Pos.Length < 2) return false;
            float eps2 = eps * eps;
            Vector3 first = tr.Pos[0];
            for (int k = 1; k < tr.Pos.Length; k++)
            {
                if ((tr.Pos[k] - first).LengthSquared > eps2)
                    return true;
            }
            return false;
        }

        private void EnsurePreviewModel()
        {
            if (_isSkeletonLockedToTarget) return;

            if (_refBones == null || _refBones.Count == 0)
                LoadReferenceBones();

            for (int i = 0; i < _refBones.Count; i++) _refBones[i].Id = i;

            if (_previewModel == null)
            {
                _previewModel = new GrannyModelFile
                {
                    Name = !string.IsNullOrEmpty(_currentModelPath) ? Path.GetFileNameWithoutExtension(_currentModelPath) : "PreviewRig",
                    Bones = new List<GrannyBone>()
                };

                for (int i = 0; i < _refBones.Count; i++)
                {
                    var b = _refBones[i];
                    _previewModel.Bones.Add(new GrannyBone
                    {
                        Id = i,
                        ParentId = b.ParentId,
                        Name = b.Name,
                        LocalPosition = b.LocalPosition,
                        LocalRotation = b.LocalRotation,
                        LocalScaleShear = b.LocalScaleShear,
                        InverseBindMatrix = b.InverseBindMatrix
                    });
                }
            }

            AdaptPreviewBonesToMarkers();

            // Populate all parts into previewModel while preserving names, textures, and individual skinning
            if (_modelParts != null && _modelParts.Count > 0)
            {
                _previewModel.Parts = new List<GrannyModelPart>(_modelParts);

                for (int pi = 0; pi < _previewModel.Parts.Count; pi++)
                {
                    var part = _previewModel.Parts[pi];
                    bool hasSkin = part.Skin != null && part.Skin.Length == part.Vertices.Length && part.Skin.Any(x => x != null && x.Length > 0);
                    if (!hasSkin || (chkForceAutoSkin.Checked && !_hasManualSkinWeights && !_hasImportedRig))
                    {
                        MixamoCharacterImport.ComputeVolumetricSkinning(part, _previewModel.Bones);
                    }
                }

                // Update combined _rawSkin for animated preview VAO
                var allSkin = new List<VertexInfluence[]>();
                foreach (var part in _previewModel.Parts)
                {
                    if (part.Skin != null) allSkin.AddRange(part.Skin);
                    else allSkin.AddRange(Enumerable.Repeat(Array.Empty<VertexInfluence>(), part.Vertices.Length));
                }
                _rawSkin = allSkin.ToArray();
            }
            else if (_baseVertices != null && _baseVertices.Length > 0 && _indices != null)
            {
                _previewModel.Parts.Clear();
                var part = new GrannyModelPart
                {
                    Name = "Mesh",
                    Vertices = _baseVertices,
                    Indices = _indices,
                    Normals = _baseNormals,
                    UVs = _rawUVs,
                    TextureName = _textureName ?? string.Empty,
                    NormalMapName = _normalMapName ?? string.Empty
                };

                if (_rawSkin != null && _rawSkin.Length == _baseVertices.Length && _rawSkin.Any(x => x != null && x.Length > 0))
                {
                    part.Skin = _rawSkin;
                }
                else if (!_hasManualSkinWeights || part.Skin == null)
                {
                    MixamoCharacterImport.ComputeVolumetricSkinning(part, _previewModel.Bones);
                    _rawSkin = part.Skin;
                }
                _previewModel.Parts.Add(part);
            }
        }

        private Matrix4[] ComputeFittedBoneWorldMatrices()
        {
            if (_previewModel == null || _previewModel.Bones.Count == 0 || _refBones == null || _refBones.Count == 0)
                return Array.Empty<Matrix4>();

            int nb = _previewModel.Bones.Count;
            for (int i = 0; i < nb; i++) _previewModel.Bones[i].Id = i;

            var uoBindWorld = new Matrix4[nb];
            for (int i = 0; i < nb; i++)
            {
                int refIdx = _refBones.FindIndex(rb => string.Equals(rb.Name, _previewModel.Bones[i].Name, StringComparison.OrdinalIgnoreCase));
                var inv = (refIdx >= 0 && refIdx < _refBones.Count) ? _refBones[refIdx].InverseBindMatrix : _previewModel.Bones[i].InverseBindMatrix;
                if (Math.Abs(inv.Determinant) > 1e-5f)
                    uoBindWorld[i] = Matrix4.Invert(inv);
                else
                    uoBindWorld[i] = Matrix4.Identity;
            }

            var children = new List<int>[nb];
            for (int i = 0; i < nb; i++) children[i] = new List<int>();
            var roots = new List<int>();

            for (int i = 0; i < nb; i++)
            {
                int p = GetParentIndex(_previewModel.Bones, i);
                if (p >= 0 && p < nb && p != i)
                    children[p].Add(i);
                else
                    roots.Add(i);
            }

            var fittedWorld = new Matrix4[nb];
            for (int i = 0; i < nb; i++)
            {
                if (Math.Abs(_previewModel.Bones[i].InverseBindMatrix.Determinant) > 1e-5f)
                    fittedWorld[i] = Matrix4.Invert(_previewModel.Bones[i].InverseBindMatrix);
                else
                    fittedWorld[i] = Matrix4.Identity;
            }

            void ComputeFitted(int idx)
            {
                string name = _previewModel.Bones[idx].Name;
                var marker = _markers.FirstOrDefault(m => string.Equals(m.BoneName, name, StringComparison.OrdinalIgnoreCase));
                if (marker == null)
                {
                    int mIdx = _markers.FindIndex(m => FindMatchingBoneIndex(_previewModel.Bones, m.BoneName) == idx);
                    if (mIdx >= 0) marker = _markers[mIdx];
                }

                if (marker == null && name.Equals("Bip01", StringComparison.OrdinalIgnoreCase))
                {
                    var pelvMarker = _markers.FirstOrDefault(m => string.Equals(m.BoneName, "Bip01 Pelvis", StringComparison.OrdinalIgnoreCase));
                    if (pelvMarker != null)
                    {
                        int pelvIdx = FindMatchingBoneIndex(_refBones, "Bip01 Pelvis");
                        Vector3 pelvToBip = Vector3.Zero;
                        if (pelvIdx >= 0 && pelvIdx < nb)
                            pelvToBip = uoBindWorld[idx].Row3.Xyz - uoBindWorld[pelvIdx].Row3.Xyz;
                        var rot = uoBindWorld[idx].ExtractRotation();
                        fittedWorld[idx] = Matrix4.CreateFromQuaternion(rot) * Matrix4.CreateTranslation(pelvMarker.Position + pelvToBip);
                    }
                    else
                    {
                        fittedWorld[idx] = uoBindWorld[idx];
                    }
                }
                else if (marker != null)
                {
                    int rotSourceIdx = idx;
                    // If marker is on opposite side of X compared to original UO bone (only when retargeting unrigged meshes without imported rig):
                    // e.g. Bip01 L placed at X < -0.01f (screen left), use rotation of symmetric bone (Bip01 R) so arm points outward!
                    if (!_hasImportedRig && marker.Position.X < -0.01f && uoBindWorld[idx].Row3.X > 0.01f)
                    {
                        int symIdx = FindMatchingBoneIndex(_refBones, marker.SymmetricBoneName ?? "");
                        if (symIdx >= 0 && symIdx < nb) rotSourceIdx = symIdx;
                    }
                    else if (!_hasImportedRig && marker.Position.X > 0.01f && uoBindWorld[idx].Row3.X < -0.01f)
                    {
                        int symIdx = FindMatchingBoneIndex(_refBones, marker.SymmetricBoneName ?? "");
                        if (symIdx >= 0 && symIdx < nb) rotSourceIdx = symIdx;
                    }

                    var rot = uoBindWorld[rotSourceIdx].ExtractRotation();
                    Matrix4 baseRot = Matrix4.CreateFromQuaternion(rot);

                    string? aimChildName = MixamoCharacterImport.GetAimChildBoneName(name);
                    if (string.IsNullOrEmpty(aimChildName) && children[idx].Count == 1)
                    {
                        int singleChild = children[idx][0];
                        if (singleChild >= 0 && singleChild < nb)
                            aimChildName = _previewModel.Bones[singleChild].Name;
                    }

                    if (!string.IsNullOrEmpty(aimChildName))
                    {
                        var childMarker = _markers.FirstOrDefault(m => string.Equals(m.BoneName, aimChildName, StringComparison.OrdinalIgnoreCase));

                        int childRefIdx = -1;
                        if (rotSourceIdx != idx)
                        {
                            string symChildName = GetSymmetricBoneName(aimChildName) ?? aimChildName;
                            childRefIdx = FindMatchingBoneIndex(_refBones, symChildName);
                        }
                        else
                        {
                            childRefIdx = FindMatchingBoneIndex(_refBones, aimChildName);
                        }

                        if (childMarker != null && childRefIdx >= 0 && childRefIdx < nb)
                        {
                            Vector3 pSelfRef = uoBindWorld[rotSourceIdx].Row3.Xyz;
                            Vector3 pChildRef = uoBindWorld[childRefIdx].Row3.Xyz;
                            Vector3 vRef = pChildRef - pSelfRef;

                            Vector3 pSelfTgt = marker.Position;
                            Vector3 pChildTgt = childMarker.Position;
                            Vector3 vTgt = pChildTgt - pSelfTgt;

                            if (vRef.LengthSquared > 1e-4f && vTgt.LengthSquared > 1e-4f)
                            {
                                vRef.Normalize();
                                vTgt.Normalize();
                                OpenTK.Mathematics.Quaternion qAim = MixamoCharacterImport.RotationBetweenVectors(vRef, vTgt);
                                baseRot = baseRot * Matrix4.CreateFromQuaternion(qAim);
                            }
                        }
                    }

                    if (marker.RotationDegrees != Vector3.Zero)
                    {
                        Matrix4 localRot = Matrix4.CreateRotationX(MathHelper.DegreesToRadians(marker.RotationDegrees.X)) *
                                           Matrix4.CreateRotationY(MathHelper.DegreesToRadians(marker.RotationDegrees.Y)) *
                                           Matrix4.CreateRotationZ(MathHelper.DegreesToRadians(marker.RotationDegrees.Z));
                        baseRot = baseRot * localRot;
                    }
                    fittedWorld[idx] = baseRot * Matrix4.CreateTranslation(marker.Position);
                }
                else
                {
                    int p = GetParentIndex(_previewModel.Bones, idx);
                    if (p >= 0 && p < nb && p != idx)
                    {
                        // Check if live original bones exist to preserve artist finger joint proportions & angles!
                        if (_liveOriginalBones != null && _liveOriginalBones.Count > 0)
                        {
                            int liveIdx = FindMatchingBoneIndex(_liveOriginalBones, name);
                            int liveP = FindMatchingBoneIndex(_liveOriginalBones, _previewModel.Bones[p].Name);
                            if (liveIdx >= 0 && liveP >= 0 && liveIdx < _liveOriginalBones.Count && liveP < _liveOriginalBones.Count)
                            {
                                var invChild = _liveOriginalBones[liveIdx].InverseBindMatrix;
                                var invParent = _liveOriginalBones[liveP].InverseBindMatrix;
                                if (Math.Abs(invChild.Determinant) > 1e-5f && Math.Abs(invParent.Determinant) > 1e-5f)
                                {
                                    var liveChildWorld = Matrix4.Invert(invChild);
                                    var liveParentWorld = Matrix4.Invert(invParent);
                                    var liveLocal = liveChildWorld * Matrix4.Invert(liveParentWorld);
                                    fittedWorld[idx] = liveLocal * fittedWorld[p];
                                    goto DistalComputed;
                                }
                            }
                        }

                        int refSourceIdx = idx;
                        int refParentIdx = p;
                        if (!_hasImportedRig && fittedWorld[p].Row3.X < -0.01f && uoBindWorld[p].Row3.X > 0.01f)
                        {
                            string symName = GetSymmetricBoneName(name) ?? name;
                            string symPName = GetSymmetricBoneName(_previewModel.Bones[p].Name) ?? _previewModel.Bones[p].Name;
                            int sIdx = FindMatchingBoneIndex(_refBones, symName);
                            int spIdx = FindMatchingBoneIndex(_refBones, symPName);
                            if (sIdx >= 0 && spIdx >= 0)
                            {
                                refSourceIdx = sIdx;
                                refParentIdx = spIdx;
                            }
                        }
                        else if (!_hasImportedRig && fittedWorld[p].Row3.X > 0.01f && uoBindWorld[p].Row3.X < -0.01f)
                        {
                            string symName = GetSymmetricBoneName(name) ?? name;
                            string symPName = GetSymmetricBoneName(_previewModel.Bones[p].Name) ?? _previewModel.Bones[p].Name;
                            int sIdx = FindMatchingBoneIndex(_refBones, symName);
                            int spIdx = FindMatchingBoneIndex(_refBones, symPName);
                            if (sIdx >= 0 && spIdx >= 0)
                            {
                                refSourceIdx = sIdx;
                                refParentIdx = spIdx;
                            }
                        }

                        var uoLocal = uoBindWorld[refSourceIdx] * Matrix4.Invert(uoBindWorld[refParentIdx]);
                        fittedWorld[idx] = uoLocal * fittedWorld[p];
                    }
                    else
                    {
                        fittedWorld[idx] = uoBindWorld[idx];
                    }
                }
            DistalComputed: ;

                foreach (int child in children[idx])
                    ComputeFitted(child);
            }

            foreach (int r in roots)
                ComputeFitted(r);

            return fittedWorld;
        }

        private void AdaptPreviewBonesToMarkers()
        {
            var fittedWorld = ComputeFittedBoneWorldMatrices();
            if (fittedWorld.Length == 0 || _previewModel == null) return;
            int nb = _previewModel.Bones.Count;

            // Recompute local transforms and inverse bind matrices for preview bones
            for (int i = 0; i < nb; i++)
            {
                int p = GetParentIndex(_previewModel.Bones, i);
                if (p >= 0 && p < nb && p != i)
                {
                    var localMat = fittedWorld[i] * Matrix4.Invert(fittedWorld[p]);
                    _previewModel.Bones[i].LocalPosition = localMat.ExtractTranslation();
                    _previewModel.Bones[i].LocalRotation = localMat.ExtractRotation();
                }
                else
                {
                    _previewModel.Bones[i].LocalPosition = fittedWorld[i].ExtractTranslation();
                    _previewModel.Bones[i].LocalRotation = fittedWorld[i].ExtractRotation();
                }
                _previewModel.Bones[i].InverseBindMatrix = Matrix4.Invert(fittedWorld[i]);
            }
        }

        private void ComputeTargetReferenceJoints()
        {
            _targetReferenceJointPositions.Clear();
            var bones = (_ghostRefBones != null && _ghostRefBones.Count > 0) ? _ghostRefBones : _refBones;
            if (bones == null || bones.Count == 0) return;

            for (int i = 0; i < bones.Count; i++)
            {
                var b = bones[i];
                if (Math.Abs(b.InverseBindMatrix.Determinant) > 1e-5f)
                {
                    var world = Matrix4.Invert(b.InverseBindMatrix);
                    _targetReferenceJointPositions[b.Name] = world.Row3.Xyz;
                }
                else
                {
                    _targetReferenceJointPositions[b.Name] = b.LocalPosition;
                }
            }
        }

        private void LoadGhostTargetBody()
        {
            if (!glControl.IsHandleCreated) return;
            _ghostVertexCount = 0;

            try
            {
                glControl.MakeCurrent();
                EnsureShaders();

                string othersFolder = Path.Combine(_basePath, "Others");
                if (!Directory.Exists(othersFolder))
                    othersFolder = Path.Combine(Granny3DControl.BasePath, "Others");

                var allVerts = new List<float>();

                string targetGhostPath = !string.IsNullOrEmpty(_ghostSkeletonPath) && File.Exists(_ghostSkeletonPath) 
                    ? _ghostSkeletonPath 
                    : _customSkeletonPath;

                if (!string.IsNullOrEmpty(targetGhostPath) && File.Exists(targetGhostPath))
                {
                    if (targetGhostPath.EndsWith(".char", StringComparison.OrdinalIgnoreCase))
                    {
                        var mdl = GrannyModelFile.Load(targetGhostPath);
                        if (mdl?.Parts != null)
                        {
                            foreach (var part in mdl.Parts)
                            {
                                if (part.Vertices == null || part.Indices == null) continue;
                                for (int i = 0; i < part.Indices.Length; i++)
                                {
                                    int vi = part.Indices[i];
                                    if (vi >= 0 && vi < part.Vertices.Length)
                                    {
                                        var v = part.Vertices[vi];
                                        var n = (part.Normals != null && vi < part.Normals.Length) ? part.Normals[vi] : Vector3.UnitZ;
                                        allVerts.Add(v.X); allVerts.Add(v.Y); allVerts.Add(v.Z);
                                        allVerts.Add(n.X); allVerts.Add(n.Y); allVerts.Add(n.Z);
                                        allVerts.Add(0f); allVerts.Add(0f);
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        var p = new GrannyFormatParser();
                        if (p.Load(targetGhostPath))
                        {
                            foreach (var m in p.Meshes)
                            {
                                if (m.Vertices.Count == 0 || m.Indices.Count == 0) continue;
                                for (int i = 0; i < m.Indices.Count; i++)
                                {
                                    int vi = m.Indices[i];
                                    if (vi >= 0 && vi < m.Vertices.Count)
                                    {
                                        var v = m.Vertices[vi];
                                        allVerts.Add(v.X); allVerts.Add(v.Y); allVerts.Add(v.Z);
                                        allVerts.Add(0f); allVerts.Add(0f); allVerts.Add(1f);
                                        allVerts.Add(0f); allVerts.Add(0f);
                                    }
                                }
                            }
                        }
                    }
                }
                else
                {
                    bool female = rbFemale.Checked;
                    string prefix = female ? "H_Female_" : "H_Male_";

                    var parts = new string[]
                    {
                        prefix + "Torso_V2_LOD2.grn",
                        prefix + "Torso_Upper_V2_LOD2.grn",
                        prefix + "Neck_V2_LOD2.grn",
                        prefix + "Head_V2_LOD2.grn",
                        prefix + "UArms_V2_LOD2.grn",
                        prefix + "FArms_V2_LOD2.grn",
                        prefix + "Hands_V2_LOD2.grn",
                        prefix + "ULegs_V2_LOD2.grn",
                        prefix + "LLegs_V2_LOD2.grn",
                        prefix + "Feet_V2_LOD2.grn",
                        prefix + "Pelvis_V2_LOD2.grn",
                    };

                    foreach (var file in parts)
                    {
                        string p = Path.Combine(othersFolder, file);
                        if (!File.Exists(p)) continue;
                        var parser = new GrannyFormatParser();
                        if (!parser.Load(p)) continue;

                        foreach (var m in parser.Meshes)
                        {
                            if (m.Vertices.Count == 0 || m.Indices.Count == 0) continue;
                            for (int i = 0; i < m.Indices.Count; i++)
                            {
                                int vi = m.Indices[i];
                                if (vi >= 0 && vi < m.Vertices.Count)
                                {
                                    var v = m.Vertices[vi];
                                    allVerts.Add(v.X); allVerts.Add(v.Y); allVerts.Add(v.Z);
                                    allVerts.Add(0f); allVerts.Add(0f); allVerts.Add(1f);
                                    allVerts.Add(0f); allVerts.Add(0f);
                                }
                            }
                        }
                    }
                }

                if (allVerts.Count > 0)
                {
                    float[] data = allVerts.ToArray();
                    _ghostVertexCount = data.Length / 8;

                    if (_ghostVao == 0) _ghostVao = GL.GenVertexArray();
                    if (_ghostVbo == 0) _ghostVbo = GL.GenBuffer();

                    GL.BindVertexArray(_ghostVao);
                    GL.BindBuffer(BufferTarget.ArrayBuffer, _ghostVbo);
                    GL.BufferData(BufferTarget.ArrayBuffer, data.Length * sizeof(float), data, BufferUsageHint.StaticDraw);

                    int stride = 8 * sizeof(float);
                    GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, 0);
                    GL.EnableVertexAttribArray(0);
                    GL.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, 3 * sizeof(float));
                    GL.EnableVertexAttribArray(1);
                    GL.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, 6 * sizeof(float));
                    GL.EnableVertexAttribArray(2);

                    GL.BindVertexArray(0);
                    GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
                }
            }
            catch { }
        }

        private void EnterClothingAdaptMode()
        {
            if (_isClothingAdaptMode) return;

            if (_baseVertices == null || _baseVertices.Length == 0)
            {
                MessageBox.Show(
                    "Veuillez charger un vêtement ou modèle 3D avant d'activer le mode adaptation.",
                    "Mode Adaptation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                UpdateAdaptationUIState();
                return;
            }

            EnsurePreviewModel();
            if (_previewModel == null || _previewModel.Bones.Count == 0)
            {
                MessageBox.Show(
                    "Aucun squelette valide n'a pu être initialisé pour ce vêtement.",
                    "Mode Adaptation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                UpdateAdaptationUIState();
                return;
            }

            // Snapshot rest pose before adaptation
            _unadaptedBaseVertices = (Vector3[])_baseVertices.Clone();
            _unadaptedBaseNormals = _baseNormals != null ? (Vector3[])_baseNormals.Clone() : null;
            _sourceMarkerPositions = _markers.Select(m => m.Position).ToArray();

            int nb = _previewModel.Bones.Count;
            _sourceBoneWorld = new Matrix4[nb];
            _sourceInvBind = new Matrix4[nb];
            for (int i = 0; i < nb; i++)
            {
                _sourceInvBind[i] = _previewModel.Bones[i].InverseBindMatrix;
                if (Math.Abs(_sourceInvBind[i].Determinant) > 1e-5f)
                    _sourceBoneWorld[i] = Matrix4.Invert(_sourceInvBind[i]);
                else
                    _sourceBoneWorld[i] = Matrix4.Identity;
            }

            _isClothingAdaptMode = true;
            ComputeTargetReferenceJoints();
            LoadGhostTargetBody();

            UpdateAdaptationUIState();
            UpdateClothingAdaptationDeformation();
            glControl.Invalidate();
        }

        private void CancelClothingAdaptation()
        {
            if (!_isClothingAdaptMode) return;

            if (_unadaptedBaseVertices != null)
            {
                _baseVertices = (Vector3[])_unadaptedBaseVertices.Clone();
                _baseNormals = _unadaptedBaseNormals != null ? (Vector3[])_unadaptedBaseNormals.Clone() : null;
            }

            if (_sourceMarkerPositions != null && _sourceMarkerPositions.Length == _markers.Count)
            {
                for (int i = 0; i < _markers.Count; i++)
                {
                    _markers[i].Position = _sourceMarkerPositions[i];
                    _markers[i].IsSnapped = false;
                }
            }

            _isClothingAdaptMode = false;
            _unadaptedBaseVertices = null;
            _unadaptedBaseNormals = null;
            _sourceBoneWorld = null;
            _sourceInvBind = null;

            EnsurePreviewModel();
            UploadMeshToGl();
            UpdateAdaptationUIState();
            UpdateNudValues();
            glControl.Invalidate();
        }


        private void FitClothingScaleToTargetBody()
        {
            if (!_isClothingAdaptMode || _unadaptedBaseVertices == null || _unadaptedBaseVertices.Length == 0) return;
            CommitPendingNudUndo();
            PushUndoState("Ajuster hauteur au corps cible");

            float minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var v in _unadaptedBaseVertices)
            {
                minZ = Math.Min(minZ, v.Z);
                maxZ = Math.Max(maxZ, v.Z);
            }

            float currentH = maxZ - minZ;
            float targetH = 1.75f;
            if (rbCustom != null && rbCustom.Checked && _refBones != null && _refBones.Count > 0)
            {
                float refMinZ = float.MaxValue, refMaxZ = float.MinValue;
                foreach (var b in _refBones)
                {
                    if (Math.Abs(b.InverseBindMatrix.Determinant) > 1e-5f)
                    {
                        float bz = Matrix4.Invert(b.InverseBindMatrix).Row3.Z;
                        refMinZ = Math.Min(refMinZ, bz);
                        refMaxZ = Math.Max(refMaxZ, bz);
                    }
                }
                if (refMaxZ > refMinZ + 0.1f) targetH = (refMaxZ - refMinZ) * 1.1f;
            }

            if (currentH > 0.05f)
            {
                float factor = targetH / currentH;
                float zOffset = -minZ * factor;

                for (int i = 0; i < _unadaptedBaseVertices.Length; i++)
                {
                    var v = _unadaptedBaseVertices[i];
                    _unadaptedBaseVertices[i] = new Vector3(v.X * factor, v.Y * factor, v.Z * factor + zOffset);
                }

                if (_sourceMarkerPositions != null)
                {
                    for (int i = 0; i < _sourceMarkerPositions.Length; i++)
                    {
                        var m = _sourceMarkerPositions[i];
                        _sourceMarkerPositions[i] = new Vector3(m.X * factor, m.Y * factor, m.Z * factor + zOffset);
                    }
                }

                int nb = _previewModel?.Bones?.Count ?? 0;
                if (_sourceBoneWorld != null && _sourceInvBind != null)
                {
                    for (int i = 0; i < nb && i < _sourceBoneWorld.Length; i++)
                    {
                        var w = _sourceBoneWorld[i];
                        var pos = w.Row3.Xyz;
                        pos = new Vector3(pos.X * factor, pos.Y * factor, pos.Z * factor + zOffset);
                        var rot = w.ExtractRotation();
                        _sourceBoneWorld[i] = Matrix4.CreateFromQuaternion(rot) * Matrix4.CreateTranslation(pos);
                        _sourceInvBind[i] = Matrix4.Invert(_sourceBoneWorld[i]);
                    }
                }

                UpdateClothingAdaptationDeformation();
                glControl.Invalidate();
            }
        }

        private void SnapAllMarkersToTargetJoints()
        {
            if (!_isClothingAdaptMode) return;
            CommitPendingNudUndo();
            PushUndoState("Aimanter tout sur le corps cible");

            ComputeTargetReferenceJoints();

            // Vérifier si le modèle a besoin d'être aligné en hauteur sur le corps cible
            if (_unadaptedBaseVertices != null && _unadaptedBaseVertices.Length > 0)
            {
                float minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var v in _unadaptedBaseVertices)
                {
                    minZ = Math.Min(minZ, v.Z);
                    maxZ = Math.Max(maxZ, v.Z);
                }
                float currentH = maxZ - minZ;
                float targetH = 1.75f;
                if (MathF.Abs(currentH - targetH) > 0.12f)
                {
                    var ask = MessageBox.Show(
                        $"Le modèle mesure actuellement {currentH:F2}m (alors que le corps cible mesure ~{targetH:F2}m).\n\n" +
                        "Voulez-vous ajuster automatiquement sa hauteur à la taille exacte du corps cible ?",
                        "📏 Adapter la taille au corps cible",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);

                    if (ask == DialogResult.Yes)
                    {
                        FitClothingScaleToTargetBody();
                    }
                }
            }

            int count = 0;
            foreach (var m in _markers)
            {
                if (_targetReferenceJointPositions.TryGetValue(m.BoneName, out Vector3 targetPos))
                {
                    m.Position = targetPos;
                    m.RotationDegrees = Vector3.Zero;
                    m.IsSnapped = true;
                    count++;
                }
            }

            UpdateClothingAdaptationDeformation();
            UpdateNudValues();
            glControl.Invalidate();

            if (lblAdaptTip != null)
            {
                lblAdaptTip.Text = $"✅ {count} articulations aimantées sur le corps cible ! Ajustez si besoin ou figez.";
            }
        }

        private void CaptureRestPoseSnapshot()
        {
            if (_baseVertices == null || _baseVertices.Length == 0) return;
            EnsurePreviewModel();
            if (_previewModel == null || _previewModel.Bones.Count == 0) return;

            _unadaptedBaseVertices = (Vector3[])_baseVertices.Clone();
            _unadaptedBaseNormals = _baseNormals != null ? (Vector3[])_baseNormals.Clone() : null;
            _sourceMarkerPositions = _markers.Select(m => m.Position).ToArray();

            int nb = _previewModel.Bones.Count;
            _sourceBoneWorld = new Matrix4[nb];
            _sourceInvBind = new Matrix4[nb];
            for (int i = 0; i < nb; i++)
            {
                _sourceInvBind[i] = _previewModel.Bones[i].InverseBindMatrix;
                if (Math.Abs(_sourceInvBind[i].Determinant) > 1e-5f)
                    _sourceBoneWorld[i] = Matrix4.Invert(_sourceInvBind[i]);
                else
                    _sourceBoneWorld[i] = Matrix4.Identity;
            }
        }

        private void FreezeDeformedPose()
        {
            if (_adaptedVertices == null)
            {
                MessageBox.Show("Aucune déformation en cours à figer.", "Figer la pose", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var res = MessageBox.Show(
                "Voulez-vous figer la nouvelle pose déformée sur le squelette cible ?\n\n" +
                "• La géométrie déformée deviendra la nouvelle pose de repos permanente du modèle.\n" +
                "• Les matrices de bind du squelette seront recalibrées sur cette nouvelle pose.\n\n" +
                "Continuer ?",
                "💾 Figer la pose déformée",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;

            // Apply frozen geometry to base mesh
            _baseVertices = (Vector3[])_adaptedVertices.Clone();
            _baseNormals = (Vector3[])_adaptedNormals.Clone();

            // Update model parts
            if (_modelParts != null && _modelParts.Count > 0)
            {
                int vOffset = 0;
                foreach (var part in _modelParts)
                {
                    int pCount = part.Vertices.Length;
                    if (vOffset + pCount <= _baseVertices.Length)
                    {
                        var newPartVerts = new Vector3[pCount];
                        var newPartNorms = new Vector3[pCount];
                        Array.Copy(_baseVertices, vOffset, newPartVerts, 0, pCount);
                        Array.Copy(_baseNormals, vOffset, newPartNorms, 0, pCount);
                        part.Vertices = newPartVerts;
                        part.Normals = newPartNorms;
                    }
                    vOffset += pCount;
                }
            }

            // Adapt bones to markers
            AdaptPreviewBonesToMarkers();

            // Re-snapshot base pose so further tweaking starts from here
            _unadaptedBaseVertices = (Vector3[])_baseVertices.Clone();
            _unadaptedBaseNormals = (Vector3[])_baseNormals.Clone();
            _sourceMarkerPositions = _markers.Select(m => m.Position).ToArray();

            int nb = _previewModel?.Bones?.Count ?? 0;
            if (_previewModel != null && _previewModel.Bones.Count > 0)
            {
                _sourceBoneWorld = new Matrix4[nb];
                _sourceInvBind = new Matrix4[nb];
                for (int i = 0; i < nb; i++)
                {
                    _sourceInvBind[i] = _previewModel.Bones[i].InverseBindMatrix;
                    if (Math.Abs(_sourceInvBind[i].Determinant) > 1e-5f)
                        _sourceBoneWorld[i] = Matrix4.Invert(_sourceInvBind[i]);
                    else
                        _sourceBoneWorld[i] = Matrix4.Identity;
                }
            }

            UploadMeshToGl();
            glControl.Invalidate();

            if (lblAdaptTip != null)
            {
                lblAdaptTip.Text = "✅ Pose déformée figée avec succès comme nouvelle pose de repos !";
            }
        }

        private void ResetToOriginalPose()
        {
            if (_unadaptedBaseVertices == null) return;

            _baseVertices = (Vector3[])_unadaptedBaseVertices.Clone();
            _baseNormals = _unadaptedBaseNormals != null ? (Vector3[])_unadaptedBaseNormals.Clone() : null;

            if (_sourceMarkerPositions != null && _sourceMarkerPositions.Length == _markers.Count)
            {
                for (int i = 0; i < _markers.Count; i++)
                {
                    _markers[i].Position = _sourceMarkerPositions[i];
                    _markers[i].IsSnapped = false;
                }
            }

            _adaptedVertices = null;
            _adaptedNormals = null;
            _liveDeformMeshWithBones = false;
            if (chkLiveDeform != null) chkLiveDeform.Checked = false;

            EnsurePreviewModel();
            UploadMeshToGl();
            UpdateNudValues();
            glControl.Invalidate();

            if (lblAdaptTip != null)
            {
                lblAdaptTip.Text = "Pose d'origine rétablie.";
            }
        }

        private void UpdateClothingAdaptationDeformation()
        {
            if (!_liveDeformMeshWithBones) return;
            if (_currentTransformTarget == RigTransformTarget.Skeleton) return;
            if (_unadaptedBaseVertices == null || _sourceInvBind == null)
            {
                CaptureRestPoseSnapshot();
            }
            if (_unadaptedBaseVertices == null || _sourceInvBind == null) return;
            if (_previewModel == null || _previewModel.Bones.Count == 0 || _indices == null) return;

            var skinToUse = _rawSkin ?? (_previewModel.Parts.Count > 0 ? _previewModel.Parts[0].Skin : null);
            if (skinToUse == null || skinToUse.Length != _unadaptedBaseVertices.Length) return;

            var currentWorld = ComputeFittedBoneWorldMatrices();
            int nb = _previewModel.Bones.Count;
            if (currentWorld.Length < nb || _sourceInvBind.Length < nb) return;

            var skinMats = new Matrix4[nb];
            for (int b = 0; b < nb; b++)
            {
                Matrix4 boneTransform = _sourceInvBind[b] * currentWorld[b];

                // Calcul de l'étirement/compression le long du segment d'os (adaptation exacte aux proportions cibles)
                string? aimChild = MixamoCharacterImport.GetAimChildBoneName(_previewModel.Bones[b].Name);
                if (!string.IsNullOrEmpty(aimChild) && _sourceMarkerPositions != null)
                {
                    int mIdx = _markers.FindIndex(m => string.Equals(m.BoneName, _previewModel.Bones[b].Name, StringComparison.OrdinalIgnoreCase));
                    int cIdx = _markers.FindIndex(m => string.Equals(m.BoneName, aimChild, StringComparison.OrdinalIgnoreCase));
                    if (mIdx >= 0 && cIdx >= 0 && mIdx < _sourceMarkerPositions.Length && cIdx < _sourceMarkerPositions.Length)
                    {
                        Vector3 vSrc = _sourceMarkerPositions[cIdx] - _sourceMarkerPositions[mIdx];
                        Vector3 vTgt = _markers[cIdx].Position - _markers[mIdx].Position;
                        float lenSrc = vSrc.Length;
                        float lenTgt = vTgt.Length;
                        if (lenSrc > 0.02f && lenTgt > 0.02f)
                        {
                            float sLen = lenTgt / lenSrc;
                            sLen = MathHelper.Clamp(sLen, 0.25f, 4.0f);
                            if (MathF.Abs(sLen - 1.0f) > 0.005f)
                            {
                                Vector3 vLocal = Vector3.TransformNormal(vSrc, _sourceInvBind[b]);
                                if (vLocal.LengthSquared > 1e-4f)
                                {
                                    Vector3 u = vLocal.Normalized();
                                    float factor = sLen - 1.0f;
                                    var scaleMat = new Matrix4(
                                        1.0f + factor * u.X * u.X, factor * u.X * u.Y, factor * u.X * u.Z, 0f,
                                        factor * u.Y * u.X, 1.0f + factor * u.Y * u.Y, factor * u.Y * u.Z, 0f,
                                        factor * u.Z * u.X, factor * u.Z * u.Y, 1.0f + factor * u.Z * u.Z, 0f,
                                        0f, 0f, 0f, 1.0f
                                    );
                                    boneTransform = _sourceInvBind[b] * scaleMat * currentWorld[b];
                                }
                            }
                        }
                    }
                }

                skinMats[b] = boneTransform;
            }

            if (_adaptedVertices == null || _adaptedVertices.Length != _unadaptedBaseVertices.Length)
                _adaptedVertices = new Vector3[_unadaptedBaseVertices.Length];
            if (_adaptedNormals == null || _adaptedNormals.Length != _unadaptedBaseVertices.Length)
                _adaptedNormals = new Vector3[_unadaptedBaseVertices.Length];

            Parallel.For(0, _unadaptedBaseVertices.Length, vi =>
            {
                var p0 = _unadaptedBaseVertices[vi];
                var n0 = (_unadaptedBaseNormals != null && vi < _unadaptedBaseNormals.Length) ? _unadaptedBaseNormals[vi] : Vector3.UnitZ;
                var infs = skinToUse[vi];

                Vector3 pDef = Vector3.Zero;
                Vector3 nDef = Vector3.Zero;
                float totalW = 0f;

                if (infs != null && infs.Length > 0)
                {
                    for (int k = 0; k < infs.Length; k++)
                    {
                        var inf = infs[k];
                        if (inf.BoneId >= 0 && inf.BoneId < nb && inf.Weight > 0.0001f)
                        {
                            pDef += Vector3.TransformPosition(p0, skinMats[inf.BoneId]) * inf.Weight;
                            nDef += Vector3.TransformNormal(n0, skinMats[inf.BoneId]) * inf.Weight;
                            totalW += inf.Weight;
                        }
                    }
                }

                if (totalW > 0.001f)
                {
                    if (MathF.Abs(totalW - 1.0f) > 0.001f)
                    {
                        pDef /= totalW;
                        nDef /= totalW;
                    }
                }
                else
                {
                    pDef = p0;
                    nDef = n0;
                }

                if (nDef.LengthSquared > 1e-4f) nDef.Normalize();
                else nDef = Vector3.UnitZ;

                _adaptedVertices[vi] = pDef;
                _adaptedNormals[vi] = nDef;
            });

            if (_interleaved == null || _interleaved.Length != _meshVertexCount * 8)
                _interleaved = new float[_meshVertexCount * 8];

            Parallel.For(0, _meshVertexCount, i =>
            {
                int vi = _indices[i];
                var p = _adaptedVertices[vi];
                var n = _adaptedNormals[vi];

                int off = i * 8;
                _interleaved[off + 0] = p.X;
                _interleaved[off + 1] = p.Y;
                _interleaved[off + 2] = p.Z;
                _interleaved[off + 3] = n.X;
                _interleaved[off + 4] = n.Y;
                _interleaved[off + 5] = n.Z;
            });

            if (glControl.IsHandleCreated)
            {
                try
                {
                    glControl.MakeCurrent();
                    if (_meshVbo != 0)
                    {
                        GL.BindBuffer(BufferTarget.ArrayBuffer, _meshVbo);
                        GL.BufferSubData(BufferTarget.ArrayBuffer, IntPtr.Zero, _interleaved.Length * sizeof(float), _interleaved);
                        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
                    }
                }
                catch { }
            }
        }

        private void UpdateAdaptationUIState()
        {
        }

        private static int FindMatchingBoneIndex(List<GrannyBone> bones, string uoTargetName)
        {
            if (bones == null || bones.Count == 0 || string.IsNullOrEmpty(uoTargetName)) return -1;

            int idx = bones.FindIndex(b => string.Equals(b.Name, uoTargetName, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) return idx;

            foreach (var (mix, uo) in MixamoRetarget.BoneMap)
            {
                if (string.Equals(uo, uoTargetName, StringComparison.OrdinalIgnoreCase))
                {
                    string cleanMix = mix.StartsWith("mixamorig:") ? mix.Substring(10) : mix;
                    idx = bones.FindIndex(b =>
                        string.Equals(b.Name, mix, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(b.Name, cleanMix, StringComparison.OrdinalIgnoreCase) ||
                        b.Name.EndsWith(":" + cleanMix, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) return idx;
                }
            }

            string lower = uoTargetName.ToLowerInvariant();
            bool isLeft = lower.Contains(" l ") || lower.Contains("left") || lower.EndsWith("_l");
            bool isRight = lower.Contains(" r ") || lower.Contains("right") || lower.EndsWith("_r");

            if (lower.Contains("head"))
                return bones.FindIndex(b => b.Name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0);
            if (lower.Contains("neck"))
                return bones.FindIndex(b => b.Name.IndexOf("neck", StringComparison.OrdinalIgnoreCase) >= 0);
            if (lower.Contains("pelvis") || lower.Contains("hips"))
                return bones.FindIndex(b => b.Name.IndexOf("pelvis", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("hips", StringComparison.OrdinalIgnoreCase) >= 0);
            if (lower.Contains("spine2") || lower.Contains("chest"))
                return bones.FindIndex(b => b.Name.IndexOf("spine2", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("spine_02", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("chest", StringComparison.OrdinalIgnoreCase) >= 0);
            if (lower.Contains("spine"))
                return bones.FindIndex(b => b.Name.IndexOf("spine", StringComparison.OrdinalIgnoreCase) >= 0);

            if (isLeft)
            {
                if (lower.Contains("finger0") || lower.Contains("thumb"))
                    return bones.FindIndex(b => (b.Name.IndexOf("thumb", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("finger0", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("finger") || lower.Contains("index") || lower.Contains("middle"))
                    return bones.FindIndex(b => (b.Name.IndexOf("index", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("finger1", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("middle", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("hand"))
                    return bones.FindIndex(b => (b.Name.IndexOf("hand", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("wrist", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("forearm"))
                    return bones.FindIndex(b => (b.Name.IndexOf("forearm", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("elbow", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("lowerarm", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("upperarm"))
                    return bones.FindIndex(b => (b.Name.IndexOf("upperarm", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("arm", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("clavicle"))
                    return bones.FindIndex(b => (b.Name.IndexOf("clavicle", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("shoulder", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("calf"))
                    return bones.FindIndex(b => (b.Name.IndexOf("calf", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("knee", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("leg", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("thigh"))
                    return bones.FindIndex(b => (b.Name.IndexOf("thigh", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("upleg", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("hip", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("foot"))
                    return bones.FindIndex(b => (b.Name.IndexOf("foot", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("ankle", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" l ", StringComparison.OrdinalIgnoreCase) >= 0));
            }
            else if (isRight)
            {
                if (lower.Contains("finger0") || lower.Contains("thumb"))
                    return bones.FindIndex(b => (b.Name.IndexOf("thumb", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("finger0", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("finger") || lower.Contains("index") || lower.Contains("middle"))
                    return bones.FindIndex(b => (b.Name.IndexOf("index", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("finger1", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("middle", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("hand"))
                    return bones.FindIndex(b => (b.Name.IndexOf("hand", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("wrist", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("forearm"))
                    return bones.FindIndex(b => (b.Name.IndexOf("forearm", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("elbow", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("lowerarm", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("upperarm"))
                    return bones.FindIndex(b => (b.Name.IndexOf("upperarm", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("arm", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("clavicle"))
                    return bones.FindIndex(b => (b.Name.IndexOf("clavicle", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("shoulder", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("calf"))
                    return bones.FindIndex(b => (b.Name.IndexOf("calf", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("knee", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("leg", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("thigh"))
                    return bones.FindIndex(b => (b.Name.IndexOf("thigh", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("upleg", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("hip", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
                if (lower.Contains("foot"))
                    return bones.FindIndex(b => (b.Name.IndexOf("foot", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("ankle", StringComparison.OrdinalIgnoreCase) >= 0) && (b.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf("_r", StringComparison.OrdinalIgnoreCase) >= 0 || b.Name.IndexOf(" r ", StringComparison.OrdinalIgnoreCase) >= 0));
            }

            return -1;
        }

        private void InitMarkersFromLiveBones(List<GrannyBone> bones)
        {
            if (bones == null || bones.Count == 0) return;

            int nb = bones.Count;
            for (int i = 0; i < nb; i++) bones[i].Id = i;
            var boneWorldMat = new Matrix4[nb];
            var boneWorldPos = new Vector3[nb];

            for (int i = 0; i < nb; i++)
            {
                var inv = bones[i].InverseBindMatrix;
                if (Math.Abs(inv.Determinant) > 1e-5f)
                {
                    boneWorldMat[i] = Matrix4.Invert(inv);
                    boneWorldPos[i] = boneWorldMat[i].Row3.Xyz;
                }
            }

            var children = new List<int>[nb];
            for (int i = 0; i < nb; i++) children[i] = new List<int>();
            var roots = new List<int>();

            for (int i = 0; i < nb; i++)
            {
                int p = GetParentIndex(bones, i);
                if (p >= 0 && p < nb && p != i)
                    children[p].Add(i);
                else
                    roots.Add(i);
            }

            void ComputeFk(int idx)
            {
                if (boneWorldPos[idx] == Vector3.Zero)
                {
                    int p = GetParentIndex(bones, idx);
                    var local = Matrix4.CreateFromQuaternion(bones[idx].LocalRotation) * Matrix4.CreateTranslation(bones[idx].LocalPosition);
                    if (p >= 0 && p < nb && p != idx)
                        boneWorldMat[idx] = local * boneWorldMat[p];
                    else
                        boneWorldMat[idx] = local;
                    boneWorldPos[idx] = boneWorldMat[idx].Row3.Xyz;
                }

                foreach (int child in children[idx])
                    ComputeFk(child);
            }

            foreach (int r in roots)
                ComputeFk(r);

            if (_refBones == null || _refBones.Count == 0) LoadReferenceBones();

            // 1. D'abord extraire toutes les positions mondiales des repères
            foreach (var m in _markers)
            {
                int bIdx = FindMatchingBoneIndex(bones, m.BoneName);
                if (bIdx >= 0 && bIdx < nb)
                {
                    m.Position = boneWorldPos[bIdx];
                }
            }

            // 2. Ensuite extraire les rotations relatives (en déduisant l'orientation qAim vers les enfants)
            foreach (var m in _markers)
            {
                int bIdx = FindMatchingBoneIndex(bones, m.BoneName);
                if (bIdx >= 0 && bIdx < nb)
                {
                    // Recover rotation offset if reference bones exist
                    if (_refBones != null && _refBones.Count > 0)
                    {
                        int refIdx = FindMatchingBoneIndex(_refBones, m.BoneName);
                        if (refIdx >= 0 && refIdx < _refBones.Count)
                        {
                            int rotSourceIdx = refIdx;
                            // Check symmetrical bone reference if mirrored
                            if (m.Position.X < -0.01f && Math.Abs(_refBones[refIdx].InverseBindMatrix.Determinant) > 1e-5f)
                            {
                                var refPos = Matrix4.Invert(_refBones[refIdx].InverseBindMatrix).Row3.X;
                                if (refPos > 0.01f)
                                {
                                    int symIdx = FindMatchingBoneIndex(_refBones, m.SymmetricBoneName ?? "");
                                    if (symIdx >= 0 && symIdx < _refBones.Count) rotSourceIdx = symIdx;
                                }
                            }
                            else if (m.Position.X > 0.01f && Math.Abs(_refBones[refIdx].InverseBindMatrix.Determinant) > 1e-5f)
                            {
                                var refPos = Matrix4.Invert(_refBones[refIdx].InverseBindMatrix).Row3.X;
                                if (refPos < -0.01f)
                                {
                                    int symIdx = FindMatchingBoneIndex(_refBones, m.SymmetricBoneName ?? "");
                                    if (symIdx >= 0 && symIdx < _refBones.Count) rotSourceIdx = symIdx;
                                }
                            }

                            if (Math.Abs(_refBones[rotSourceIdx].InverseBindMatrix.Determinant) > 1e-5f && Math.Abs(boneWorldMat[bIdx].Determinant) > 1e-5f)
                            {
                                var refWorld = Matrix4.Invert(_refBones[rotSourceIdx].InverseBindMatrix);
                                var refRotMat = Matrix4.CreateFromQuaternion(refWorld.ExtractRotation());

                                // Vérifier si l'os a un os enfant cible (Aim)
                                string? aimChildName = MixamoCharacterImport.GetAimChildBoneName(m.BoneName);
                                Matrix4 baseRefRot = refRotMat;
                                if (!string.IsNullOrEmpty(aimChildName))
                                {
                                    var childMarker = _markers.FirstOrDefault(x => string.Equals(x.BoneName, aimChildName, StringComparison.OrdinalIgnoreCase));
                                    int childRefIdx = -1;
                                    if (rotSourceIdx != refIdx)
                                    {
                                        string symChildName = GetSymmetricBoneName(aimChildName) ?? aimChildName;
                                        childRefIdx = FindMatchingBoneIndex(_refBones, symChildName);
                                    }
                                    else
                                    {
                                        childRefIdx = FindMatchingBoneIndex(_refBones, aimChildName);
                                    }

                                    if (childMarker != null && childRefIdx >= 0 && childRefIdx < _refBones.Count)
                                    {
                                        Vector3 pSelfRef = refWorld.Row3.Xyz;
                                        Vector3 pChildRef = Matrix4.Invert(_refBones[childRefIdx].InverseBindMatrix).Row3.Xyz;
                                        Vector3 vRef = pChildRef - pSelfRef;
                                        Vector3 vTgt = childMarker.Position - m.Position;
                                        if (vRef.LengthSquared > 1e-4f && vTgt.LengthSquared > 1e-4f)
                                        {
                                            vRef.Normalize();
                                            vTgt.Normalize();
                                            OpenTK.Mathematics.Quaternion qAim = MixamoCharacterImport.RotationBetweenVectors(vRef, vTgt);
                                            baseRefRot = baseRefRot * Matrix4.CreateFromQuaternion(qAim);
                                        }
                                    }
                                }

                                var curRotMat = Matrix4.CreateFromQuaternion(boneWorldMat[bIdx].ExtractRotation());
                                var diffMat = Matrix4.Invert(baseRefRot) * curRotMat;

                                float sinY = -diffMat.Row0.Z;
                                float rotY = MathF.Asin(MathHelper.Clamp(sinY, -1f, 1f));
                                float cosY = MathF.Cos(rotY);
                                float rotX = 0f; float rotZ = 0f;
                                if (MathF.Abs(cosY) > 1e-4f)
                                {
                                    rotX = MathF.Atan2(diffMat.Row1.Z, diffMat.Row2.Z);
                                    rotZ = MathF.Atan2(diffMat.Row0.Y, diffMat.Row0.X);
                                }
                                var deg = new Vector3(MathHelper.RadiansToDegrees(rotX), MathHelper.RadiansToDegrees(rotY), MathHelper.RadiansToDegrees(rotZ));
                                if (deg.LengthSquared > 0.01f)
                                {
                                    m.RotationDegrees = deg;
                                }
                                else
                                {
                                    m.RotationDegrees = Vector3.Zero;
                                }
                            }
                        }
                    }
                }
            }

            UpdateNudValues();
        }

        private void AutoPlaceMixamoLandmarks()
        {
            if (_baseVertices == null || _baseVertices.Length == 0) return;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            foreach (var v in _baseVertices)
            {
                minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
                minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);
            }

            float height = Math.Max(0.1f, maxZ - minZ);
            float halfWidth = Math.Max(0.05f, (maxX - minX) * 0.5f);
            float midY = (minY + maxY) * 0.5f;

            void SetPos(string name, Vector3 pos)
            {
                var m = _markers.FirstOrDefault(x => string.Equals(x.BoneName, name, StringComparison.OrdinalIgnoreCase));
                if (m != null) m.Position = pos;
            }

            // 1. Menton / Tête (Chin)
            SetPos("Bip01 Head", new Vector3(0f, midY, minZ + height * 0.88f));
            SetPos("Bip01 Neck", new Vector3(0f, midY, minZ + height * 0.82f));

            // 2. Bassin / Entrejambe (Groin / Pelvis)
            SetPos("Bip01 Spine2", new Vector3(0f, midY, minZ + height * 0.72f)); // Poitrine / Cage Thoracique
            SetPos("Bip01 Spine", new Vector3(0f, midY, minZ + height * 0.60f));  // Abdomen / Nombril
            SetPos("Bip01 Pelvis", new Vector3(0f, midY, minZ + height * 0.52f)); // Bassin / Hanches

            // 3. Bras (Clavicules, Épaules, Coudes, Poignets) - D = -X (Écran Gauche), G = +X (Écran Droite)
            float armY = midY;
            SetPos("Bip01 R Clavicle", new Vector3(-halfWidth * 0.25f, armY, minZ + height * 0.77f));
            SetPos("Bip01 L Clavicle", new Vector3(halfWidth * 0.25f, armY, minZ + height * 0.77f));

            SetPos("Bip01 R UpperArm", new Vector3(-halfWidth * 0.45f, armY, minZ + height * 0.76f));
            SetPos("Bip01 L UpperArm", new Vector3(halfWidth * 0.45f, armY, minZ + height * 0.76f));

            // Coudes (Elbows)
            SetPos("Bip01 R Forearm", new Vector3(-halfWidth * 0.72f, armY, minZ + height * 0.74f));
            SetPos("Bip01 L Forearm", new Vector3(halfWidth * 0.72f, armY, minZ + height * 0.74f));

            // Poignets (Wrists)
            SetPos("Bip01 R Hand", new Vector3(-halfWidth * 0.90f, armY, minZ + height * 0.72f));
            SetPos("Bip01 L Hand", new Vector3(halfWidth * 0.90f, armY, minZ + height * 0.72f));

            // Pouces et Doigts (Thumbs & Fingers)
            SetPos("Bip01 R Finger0", new Vector3(-halfWidth * 0.95f, armY + 0.035f, minZ + height * 0.71f));
            SetPos("Bip01 R Finger1", new Vector3(-halfWidth * 1.00f, armY - 0.015f, minZ + height * 0.71f));

            SetPos("Bip01 L Finger0", new Vector3(halfWidth * 0.95f, armY + 0.035f, minZ + height * 0.71f));
            SetPos("Bip01 L Finger1", new Vector3(halfWidth * 1.00f, armY - 0.015f, minZ + height * 0.71f));

            // 4. Jambes (Hanches, Genoux, Chevilles)
            SetPos("Bip01 R Thigh", new Vector3(-halfWidth * 0.22f, midY, minZ + height * 0.48f));
            SetPos("Bip01 L Thigh", new Vector3(halfWidth * 0.22f, midY, minZ + height * 0.48f));

            // Genoux (Knees)
            SetPos("Bip01 R Calf", new Vector3(-halfWidth * 0.22f, midY + 0.01f, minZ + height * 0.26f));
            SetPos("Bip01 L Calf", new Vector3(halfWidth * 0.22f, midY + 0.01f, minZ + height * 0.26f));

            // Chevilles (Ankles)
            SetPos("Bip01 R Foot", new Vector3(-halfWidth * 0.22f, midY + 0.03f, minZ + height * 0.04f));
            SetPos("Bip01 L Foot", new Vector3(halfWidth * 0.22f, midY + 0.03f, minZ + height * 0.04f));

            UpdateNudValues();
            EnsurePreviewModel();
            glControl.Invalidate();
        }

        private void RecalculateArmSkinning()
        {
            EnsurePreviewModel();
            if (_previewModel == null || _previewModel.Parts.Count == 0) return;
            int totalVerts = 0;
            foreach (var part in _previewModel.Parts)
            {
                MixamoCharacterImport.ComputeVolumetricSkinning(part, _previewModel.Bones);
                totalVerts += part.Vertices.Length;
            }

            var allSkin = new List<VertexInfluence[]>();
            foreach (var part in _previewModel.Parts)
            {
                if (part.Skin != null) allSkin.AddRange(part.Skin);
                else allSkin.AddRange(Enumerable.Repeat(Array.Empty<VertexInfluence>(), part.Vertices.Length));
            }
            _rawSkin = allSkin.ToArray();

            MessageBox.Show($"Skinning recalculé avec succès ({totalVerts:N0} sommets mis à jour).\nLa cage thoracique et le torse sont préservés rigides sans écrasement latéral.", "Auto-Rig Studio", MessageBoxButtons.OK, MessageBoxIcon.Information);
            glControl.Invalidate();
        }

        private void RecalculateAllSkinning()
        {
            EnsurePreviewModel();
            if (_previewModel == null || _previewModel.Parts.Count == 0) return;
            int totalVerts = 0;
            foreach (var part in _previewModel.Parts)
            {
                MixamoCharacterImport.ComputeVolumetricSkinning(part, _previewModel.Bones);
                totalVerts += part.Vertices.Length;
            }

            var allSkin = new List<VertexInfluence[]>();
            foreach (var part in _previewModel.Parts)
            {
                if (part.Skin != null) allSkin.AddRange(part.Skin);
                else allSkin.AddRange(Enumerable.Repeat(Array.Empty<VertexInfluence>(), part.Vertices.Length));
            }
            _rawSkin = allSkin.ToArray();

            MessageBox.Show($"Skinning volumétrique complet recalculé pour {_previewModel.Parts.Count} mesh(s) ({totalVerts:N0} sommets au total).", "Auto-Rig Studio", MessageBoxButtons.OK, MessageBoxIcon.Information);
            glControl.Invalidate();
        }

        private void AlignArmsToHorizontalTPose(bool silent = false)
        {
            if (_markers == null || _markers.Count == 0) return;

            if (!silent)
            {
                CommitPendingNudUndo();
                PushUndoState("Aligner bras en T-Pose");
            }

            bool hasPonytail = _markers.Any(m => m.BoneName.StartsWith("Bip01 Ponytail1", StringComparison.OrdinalIgnoreCase) ||
                                                 m.BoneName.StartsWith("Bip01 Ponytail2", StringComparison.OrdinalIgnoreCase));

            if (hasPonytail)
            {
                // Centaur arm alignment:
                var neck3 = _markers.FirstOrDefault(m => string.Equals(m.BoneName, "Bip01 Neck3", StringComparison.OrdinalIgnoreCase));
                var head = _markers.FirstOrDefault(m => string.Equals(m.BoneName, "Bip01 Head", StringComparison.OrdinalIgnoreCase));
                var neck2 = _markers.FirstOrDefault(m => string.Equals(m.BoneName, "Bip01 Neck2", StringComparison.OrdinalIgnoreCase));

                float shoulderZ = 1.55f;
                float shoulderY = -1.05f;

                if (neck3 != null)
                {
                    shoulderZ = neck3.Position.Z - 0.06f;
                    shoulderY = neck3.Position.Y;
                }
                else if (neck2 != null)
                {
                    shoulderZ = neck2.Position.Z + 0.12f;
                    shoulderY = neck2.Position.Y;
                }
                else if (head != null)
                {
                    shoulderZ = head.Position.Z - 0.22f;
                    shoulderY = head.Position.Y;
                }

                float armSpan = 0.85f;
                if (_baseVertices != null && _baseVertices.Length > 0)
                {
                    var armVerts = _baseVertices.Where(v => v.Z >= shoulderZ - 0.25f && v.Z <= shoulderZ + 0.25f).ToList();
                    if (armVerts.Count > 0)
                    {
                        float maxX = armVerts.Max(v => Math.Abs(v.X));
                        if (maxX > 0.40f) armSpan = maxX;
                    }
                }

                // Place right arm (negative X) and left arm (positive X)
                SetMarkerPosAndResetRot("Bip01 Ponytail1", new Vector3(-armSpan * 0.20f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 Ponytail11", new Vector3(-armSpan * 0.38f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 Ponytail12", new Vector3(-armSpan * 0.58f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 Ponytail13", new Vector3(-armSpan * 0.78f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 Ponytail14", new Vector3(-armSpan * 0.92f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("CP_Grasp_RHand", new Vector3(-armSpan * 0.98f, shoulderY, shoulderZ));

                SetMarkerPosAndResetRot("Bip01 Ponytail2", new Vector3(armSpan * 0.20f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 Ponytail21", new Vector3(armSpan * 0.38f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 Ponytail22", new Vector3(armSpan * 0.58f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 Ponytail23", new Vector3(armSpan * 0.78f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 Ponytail24", new Vector3(armSpan * 0.92f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("CP_Grasp_LHand", new Vector3(armSpan * 0.98f, shoulderY, shoulderZ));
            }
            else
            {
                // Humanoid arm alignment:
                var neck = _markers.FirstOrDefault(m => string.Equals(m.BoneName, "Bip01 Neck", StringComparison.OrdinalIgnoreCase));
                var spine2 = _markers.FirstOrDefault(m => string.Equals(m.BoneName, "Bip01 Spine2", StringComparison.OrdinalIgnoreCase));

                float shoulderZ = 1.34f;
                float shoulderY = 0.035f;

                if (neck != null)
                {
                    shoulderZ = neck.Position.Z - 0.04f;
                    shoulderY = neck.Position.Y;
                }
                else if (spine2 != null)
                {
                    shoulderZ = spine2.Position.Z + 0.12f;
                    shoulderY = spine2.Position.Y;
                }

                float armSpan = 0.75f;
                if (_baseVertices != null && _baseVertices.Length > 0)
                {
                    var armVerts = _baseVertices.Where(v => v.Z >= shoulderZ - 0.25f && v.Z <= shoulderZ + 0.25f).ToList();
                    if (armVerts.Count > 0)
                    {
                        float maxX = armVerts.Max(v => Math.Abs(v.X));
                        if (maxX > 0.35f) armSpan = maxX;
                    }
                }

                SetMarkerPosAndResetRot("Bip01 R Clavicle", new Vector3(-armSpan * 0.12f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 R UpperArm", new Vector3(-armSpan * 0.32f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 R Forearm", new Vector3(-armSpan * 0.62f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 R Hand", new Vector3(-armSpan * 0.90f, shoulderY, shoulderZ));

                SetMarkerPosAndResetRot("Bip01 L Clavicle", new Vector3(armSpan * 0.12f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 L UpperArm", new Vector3(armSpan * 0.32f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 L Forearm", new Vector3(armSpan * 0.62f, shoulderY, shoulderZ));
                SetMarkerPosAndResetRot("Bip01 L Hand", new Vector3(armSpan * 0.90f, shoulderY, shoulderZ));
            }

            _previewModel = null;
            EnsurePreviewModel();
            UpdateNudValues();
            glControl.Invalidate();

            if (!silent)
            {
                string msg = hasPonytail
                    ? "Les bras du buste centaure (Ponytail1 & Ponytail2) ont été parfaitement alignés à l'horizontale en T-Pose !"
                    : "Les bras ont été alignés à l'horizontale en T-Pose !";
                MessageBox.Show(msg, "Alignement T-Pose", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void SetMarkerPosAndResetRot(string boneName, Vector3 pos)
        {
            var m = _markers.FirstOrDefault(x => string.Equals(x.BoneName, boneName, StringComparison.OrdinalIgnoreCase));
            if (m != null)
            {
                m.Position = pos;
                m.RotationDegrees = Vector3.Zero;
            }
        }

        private float ComputeAnimPosScale()
        {
            static float Extent(IEnumerable<GrannyBone> bones)
            {
                Vector3 mn = new Vector3(float.MaxValue), mx = new Vector3(float.MinValue);
                bool any = false;
                foreach (var b in bones)
                {
                    if (Math.Abs(b.InverseBindMatrix.Determinant) <= 1e-12f) continue;
                    var p = Matrix4.Invert(b.InverseBindMatrix).Row3.Xyz;
                    mn = Vector3.ComponentMin(mn, p);
                    mx = Vector3.ComponentMax(mx, p);
                    any = true;
                }
                if (!any) return 0f;
                var d = mx - mn;
                return Math.Max(d.X, Math.Max(d.Y, d.Z));
            }

            if (_previewModel == null || _refBones == null || _refBones.Count == 0) return 1f;

            // Existing UO rig (manual skin weights): the clip and the model share the
            // same units, so no scale conversion. Only Mixamo/FBX re-fits (auto-skin)
            // need the preview-vs-reference scale ratio.
            if (_hasManualSkinWeights) return 1f;

            float prev = Extent(_previewModel.Bones);
            float orig = Extent(_refBones);
            if (prev < 1e-6f || orig < 1e-6f) return 1f;
            float s = prev / orig;
            return (s > 1e-6f && s < 1e6f) ? s : 1f;
        }

        private static bool SameOrientation(OpenTK.Mathematics.Quaternion a, OpenTK.Mathematics.Quaternion b)
        {
            float dot = Math.Abs(a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W);
            return dot > 0.999f;
        }

        // World matrix of a bone inside the CLIP's own hierarchy (names resolved through
        // the clip skeleton), using track values at time t (rest pose when no track).
        private static Matrix4 ClipWorldMatrix(GrannyAnimation anim, string boneName, float t, int depth)
        {
            if (depth > 64 || anim == null || anim.SkeletonByName == null
                || !anim.SkeletonByName.TryGetValue(boneName, out var cb))
                return Matrix4.Identity;

            Vector3 pos = cb.LocalPosition;
            OpenTK.Mathematics.Quaternion rot = cb.LocalRotation;
            if (anim.TracksByName != null && anim.TracksByName.TryGetValue(boneName, out var tr))
            {
                if (tr.Pos != null && tr.Pos.Length > 0) pos = tr.EvaluatePos(t);
                if (tr.Rot != null && tr.Rot.Length > 0) rot = tr.EvaluateRot(t);
            }

            Matrix4 local = Matrix4.CreateFromQuaternion(rot) * Matrix4.CreateTranslation(pos);
            if (cb.ParentId >= 0 && cb.ParentId < anim.Skeleton.Count && cb.ParentId != cb.Id)
            {
                string pn = anim.Skeleton[cb.ParentId].Name;
                if (!string.IsNullOrEmpty(pn))
                    return local * ClipWorldMatrix(anim, pn, t, depth + 1);
            }
            return local;
        }

        private void ApplyAnimationPose(float time)
        {
            EnsurePreviewModel();
            if (_previewModel == null || _previewModel.Bones.Count == 0) return;
            if (_testAnim == null && _fingerFlexAmount <= 0.001f) return;

            int nb = _previewModel.Bones.Count;
            if (_boneWorldMatrices == null || _boneWorldMatrices.Length != nb)
                _boneWorldMatrices = new Matrix4[nb];

            // Les pistes sont dans l'unité d'origine du clip ; le squelette du preview est ajusté aux marqueurs.
            float animPosScale = ComputeAnimPosScale();

            var children = new List<int>[nb];
            for (int i = 0; i < nb; i++) children[i] = new List<int>();
            var roots = new List<int>();

            for (int i = 0; i < nb; i++)
            {
                int p = GetParentIndex(_previewModel.Bones, i);
                if (p >= 0 && p < nb && p != i)
                    children[p].Add(i);
                else
                    roots.Add(i);
            }

            // Coordinate orientation compensation for 3ds Max Root Dummy tracks (e.g. Master_Blackthorn):
            GrannyTrack? trMaster = _testAnim?.Tracks?.FirstOrDefault(t => t.Name != null && t.Name.StartsWith("master_", StringComparison.OrdinalIgnoreCase));
            OpenTK.Mathematics.Quaternion rMaster = trMaster != null ? trMaster.EvaluateRot(time) : OpenTK.Mathematics.Quaternion.Identity;
            // If the preview skeleton already carries a master_* bone with the SAME
            // orientation, that orientation is already applied through the parent chain;
            // re-applying it here would double-rotate the whole body.
            if (trMaster != null)
            {
                var modelMaster = _previewModel?.Bones?.FirstOrDefault(b => !string.IsNullOrEmpty(b.Name) &&
                    b.Name.StartsWith("master_", StringComparison.OrdinalIgnoreCase));
                if (modelMaster != null && SameOrientation(modelMaster.LocalRotation, rMaster))
                    rMaster = OpenTK.Mathematics.Quaternion.Identity;
            }

            void EvalBone(int idx)
            {
                var bone = _previewModel.Bones[idx];
                GrannyTrack? track = null;
                if (_testAnim != null)
                {
                    if (_testAnim.TracksByName != null && _testAnim.TracksByName.TryGetValue(bone.Name, out track))
                    {
                    }
                    else if (_testAnim.Tracks != null)
                    {
                        track = _testAnim.Tracks.FirstOrDefault(t => string.Equals(t.Name, bone.Name, StringComparison.OrdinalIgnoreCase));
                    }

                    if (track == null && _testAnim.Tracks != null)
                    {
                        string bName = bone.Name;
                        foreach (var (mix, uo) in MixamoRetarget.BoneMap)
                        {
                            if (string.Equals(bName, mix, StringComparison.OrdinalIgnoreCase) ||
                                bName.EndsWith(":" + (mix.Contains(':') ? mix.Substring(mix.IndexOf(':') + 1) : mix), StringComparison.OrdinalIgnoreCase))
                            {
                                track = _testAnim.Tracks.FirstOrDefault(t => string.Equals(t.Name, uo, StringComparison.OrdinalIgnoreCase));
                                if (track != null) break;
                            }
                            else if (string.Equals(bName, uo, StringComparison.OrdinalIgnoreCase))
                            {
                                track = _testAnim.Tracks.FirstOrDefault(t => string.Equals(t.Name, mix, StringComparison.OrdinalIgnoreCase) ||
                                                                            t.Name.EndsWith(":" + (mix.Contains(':') ? mix.Substring(mix.IndexOf(':') + 1) : mix), StringComparison.OrdinalIgnoreCase));
                                if (track != null) break;
                            }
                        }
                    }
                }

                Matrix4 localTransform;
                int p = GetParentIndex(_previewModel.Bones, idx);
                bool isDummyRoot = bone.Name.Equals("__Root", StringComparison.OrdinalIgnoreCase) ||
                                   bone.Name.StartsWith("master_", StringComparison.OrdinalIgnoreCase);

                bool isRoot = p < 0 || p >= nb || p == idx ||
                              bone.Name.Equals("Bip01", StringComparison.OrdinalIgnoreCase) ||
                              (p >= 0 && p < nb && (_previewModel.Bones[p].Name.Equals("__Root", StringComparison.OrdinalIgnoreCase) ||
                                                    _previewModel.Bones[p].Name.StartsWith("master_", StringComparison.OrdinalIgnoreCase)));

                if (isDummyRoot)
                {
                    // __Root and Master_* are 3ds Max scene helper/dummy objects without skinning weights.
                    // In UO/Iris mesh assets, keeping their rest bind prevents 3ds Max exporter coordinate flips from throwing the character off-axis.
                    localTransform = Matrix4.CreateFromQuaternion(bone.LocalRotation) * Matrix4.CreateTranslation(bone.LocalPosition);
                }
                else if (track != null)
                {
                    Vector3 pos;
                    OpenTK.Mathematics.Quaternion rot;
                    if (bone.Name.Equals("Bip01", StringComparison.OrdinalIgnoreCase))
                    {
                        rot = rMaster * track.EvaluateRot(time);
                        Vector3 delta = Vector3.Zero;
                        if (track.Pos != null && track.Pos.Length > 0)
                        {
                            Vector3 trPos = track.EvaluatePos(time);
                            Vector3 restPos = track.Pos[0];
                            Vector3 localDelta = trPos - restPos;
                            delta = Vector3.TransformVector(localDelta, Matrix4.CreateFromQuaternion(rMaster));
                        }
                        pos = bone.LocalPosition + delta * animPosScale;
                        // Same clip->mesh frame as the other bones: Bip01 must use the
                        // clip's absolute values (not bind + delta from key 0) so it lines
                        // up with the absolute Pelvis/Spine tracks.
                        if (animPosScale == 1f && track.Pos != null && track.Pos.Length > 0)
                            pos = Vector3.TransformVector(track.EvaluatePos(time), Matrix4.CreateFromQuaternion(rMaster));
                    }
                    else if (isRoot)
                    {
                        rot = track.EvaluateRot(time);
                        Vector3 delta = Vector3.Zero;
                        if (track.Pos != null && track.Pos.Length > 0)
                        {
                            Vector3 trPos = track.EvaluatePos(time);
                            Vector3 restPos = track.Pos[0];
                            Vector3 localDelta = trPos - restPos;
                            delta = Vector3.TransformVector(localDelta, Matrix4.CreateFromQuaternion(rMaster));
                        }
                        pos = bone.LocalPosition + delta * animPosScale;
                    }
                    else
                    {
                        Vector3 delta = Vector3.Zero;
                        if (bone.Name.StartsWith("CP_", StringComparison.OrdinalIgnoreCase))
                        {
                            pos = track.EvaluatePos(time) * animPosScale;
                        }
                        else
                        {
                            if (track.Pos != null && track.Pos.Length > 1 && TrackPositionVaries(track, 0.005f))
                            {
                                Vector3 trPos = track.EvaluatePos(time);
                                Vector3 restPos = track.Pos[0];
                                delta = trPos - restPos;
                            }
                            pos = bone.LocalPosition + delta * animPosScale;
                        }
                        rot = track.EvaluateRot(time);
                    }
                    localTransform = Matrix4.CreateFromQuaternion(rot) * Matrix4.CreateTranslation(pos);

                    // Re-parenting: some clips make a bone a sibling of the mesh's parent
                    // (e.g. Pelvis under master_* in the clip vs under Bip01 in the mesh).
                    // Re-express the bone in the mesh parent's frame so it doesn't tear.
                    if (!isDummyRoot && !bone.Name.Equals("Bip01", StringComparison.OrdinalIgnoreCase)
                        && p >= 0 && p < nb && p != idx && animPosScale == 1f
                        && _testAnim?.Skeleton != null && _testAnim.SkeletonByName != null
                        && _testAnim.SkeletonByName.TryGetValue(bone.Name, out var clipBone)
                        && clipBone.ParentId >= 0 && clipBone.ParentId < _testAnim.Skeleton.Count
                        && clipBone.ParentId != clipBone.Id)
                    {
                        string clipParentName = _testAnim.Skeleton[clipBone.ParentId].Name;
                        string meshParentName = _previewModel.Bones[p].Name;
                        if (!string.IsNullOrEmpty(clipParentName) && !string.IsNullOrEmpty(meshParentName)
                            && !clipParentName.Equals(meshParentName, StringComparison.OrdinalIgnoreCase)
                            && _testAnim.TracksByName.ContainsKey(meshParentName))
                        {
                            Matrix4 wBone = ClipWorldMatrix(_testAnim, bone.Name, time, 0);
                            Matrix4 wParent = ClipWorldMatrix(_testAnim, meshParentName, time, 0);
                            if (Math.Abs(wParent.Determinant) > 1e-6f)
                            {
                                Matrix4 conv = wBone * Matrix4.Invert(wParent);
                                localTransform = conv;
                            }
                        }
                    }
                }
                else
                {
                    localTransform = Matrix4.CreateFromQuaternion(bone.LocalRotation) * Matrix4.CreateTranslation(bone.LocalPosition);
                }

                // Apply Finger Flex (Fist curl) if active!
                if (_fingerFlexAmount > 0.001f)
                {
                    string bName = bone.Name;
                    bool isLeft = bName.Contains(" L ");
                    bool isRight = bName.Contains(" R ");
                    if (isLeft || isRight)
                    {
                        // In UO Biped / 3ds Max Character Studio, both Left and Right fingers curl inward around local +Z!
                        if (bName.Contains("Finger11"))
                        {
                            float angle11 = _fingerFlexAmount * MathHelper.DegreesToRadians(80f);
                            localTransform = Matrix4.CreateRotationZ(angle11) * localTransform;
                        }
                        else if (bName.Contains("Finger1"))
                        {
                            float angle1 = _fingerFlexAmount * MathHelper.DegreesToRadians(70f);
                            localTransform = Matrix4.CreateRotationZ(angle1) * localTransform;
                        }
                        else if (bName.Contains("Finger01"))
                        {
                            float angle01 = _fingerFlexAmount * MathHelper.DegreesToRadians(55f);
                            float signY = isLeft ? -1f : 1f;
                            localTransform = Matrix4.CreateRotationY(angle01 * 0.3f * signY) * Matrix4.CreateRotationZ(angle01) * localTransform;
                        }
                        else if (bName.Contains("Finger0"))
                        {
                            float angle0 = _fingerFlexAmount * MathHelper.DegreesToRadians(45f);
                            float signX = isLeft ? 1f : -1f;
                            float signY = isLeft ? -1f : 1f;
                            localTransform = Matrix4.CreateRotationX(angle0 * 0.6f * signX) *
                                             Matrix4.CreateRotationY(angle0 * 0.6f * signY) *
                                             Matrix4.CreateRotationZ(angle0 * 0.7f) * localTransform;
                        }
                    }
                }

                if (p >= 0 && p < nb && p != idx)
                {
                    _boneWorldMatrices[idx] = localTransform * _boneWorldMatrices[p];
                }
                else
                {
                    _boneWorldMatrices[idx] = localTransform;
                }

                foreach (int child in children[idx])
                    EvalBone(child);
            }

            foreach (int r in roots)
                EvalBone(r);

            // CPU skinning deformation for the animated test mesh
            var skinToUse = _rawSkin ?? (_previewModel.Parts.Count > 0 ? _previewModel.Parts[0].Skin : null);
            if (_baseVertices != null && _indices != null && skinToUse != null && skinToUse.Length == _baseVertices.Length)
            {
                if (_animatedInterleaved == null || _animatedInterleaved.Length != _meshVertexCount * 8)
                    _animatedInterleaved = new float[_meshVertexCount * 8];

                if (_animBaseVertices == null || _animBaseVertices.Length != _baseVertices.Length)
                    _animBaseVertices = new Vector3[_baseVertices.Length];

                var skinMats = new Matrix4[nb];
                for (int b = 0; b < nb; b++)
                    skinMats[b] = _previewModel.Bones[b].InverseBindMatrix * _boneWorldMatrices[b];

                void DeformBaseVertex(int vi)
                {
                    var p0 = _baseVertices[vi];
                    var infs = skinToUse[vi];

                    Vector3 pAnim = Vector3.Zero;
                    float totalW = 0f;
                    if (infs != null && infs.Length > 0)
                    {
                        foreach (var inf in infs)
                        {
                            if (inf.BoneId >= 0 && inf.BoneId < nb && inf.Weight > 0.0001f)
                            {
                                pAnim += Vector3.TransformPosition(p0, skinMats[inf.BoneId]) * inf.Weight;
                                totalW += inf.Weight;
                            }
                        }
                    }
                    if (totalW > 0.001f)
                    {
                        if (MathF.Abs(totalW - 1.0f) > 0.001f)
                            pAnim /= totalW;
                    }
                    else
                    {
                        pAnim = p0;
                    }

                    _animBaseVertices[vi] = pAnim;
                }

                if (_baseVertices.Length > 2048)
                {
                    Parallel.For(0, _baseVertices.Length, DeformBaseVertex);
                }
                else
                {
                    for (int vi = 0; vi < _baseVertices.Length; vi++)
                    {
                        DeformBaseVertex(vi);
                    }
                }

                // Verrouillage au sol : le point le plus bas du mesh animé reste à la hauteur du point le plus bas
                // au repos (les pistes de Bip01/Die/Pillage/TakeDamage dérivent en Z et font "monter" les pieds).
                if (_animBaseVertices.Length > 0 && _baseVertices.Length == _animBaseVertices.Length)
                {
                    float restMinZ = float.MaxValue, animMinZ = float.MaxValue;
                    for (int vi = 0; vi < _baseVertices.Length; vi++)
                    {
                        if (_baseVertices[vi].Z < restMinZ) restMinZ = _baseVertices[vi].Z;
                        if (_animBaseVertices[vi].Z < animMinZ) animMinZ = _animBaseVertices[vi].Z;
                    }
                    float dz = restMinZ - animMinZ;
                    if (Math.Abs(dz) > 1e-5f)
                    {
                        for (int vi = 0; vi < _animBaseVertices.Length; vi++)
                            _animBaseVertices[vi].Z += dz;

                        // Shift the skeleton by the same amount so the bone overlay stays
                        // aligned with the ground-locked mesh (the skinning already used the
                        // pre-lock matrices, so only the drawn bones need the offset).
                        if (_boneWorldMatrices != null)
                        {
                            var shift = Matrix4.CreateTranslation(0f, 0f, dz);
                            for (int b = 0; b < _boneWorldMatrices.Length; b++)
                                _boneWorldMatrices[b] = _boneWorldMatrices[b] * shift;
                        }
                    }
                }

                void FillInterleaved(int i)
                {
                    int vi = _indices[i];
                    Vector3 pAnim = _animBaseVertices[vi];

                    int off = i * 8;
                    _animatedInterleaved[off + 0] = pAnim.X;
                    _animatedInterleaved[off + 1] = pAnim.Y;
                    _animatedInterleaved[off + 2] = pAnim.Z;
                    _animatedInterleaved[off + 3] = _interleaved != null ? _interleaved[off + 3] : 0f;
                    _animatedInterleaved[off + 4] = _interleaved != null ? _interleaved[off + 4] : 0f;
                    _animatedInterleaved[off + 5] = _interleaved != null ? _interleaved[off + 5] : 1f;
                    _animatedInterleaved[off + 6] = _interleaved != null ? _interleaved[off + 6] : 0f;
                    _animatedInterleaved[off + 7] = _interleaved != null ? _interleaved[off + 7] : 0f;
                }

                if (_meshVertexCount > 2048)
                {
                    Parallel.For(0, _meshVertexCount, FillInterleaved);
                }
                else
                {
                    for (int i = 0; i < _meshVertexCount; i++)
                    {
                        FillInterleaved(i);
                    }
                }

                // Upload deformed vertices
                if (glControl.IsHandleCreated)
                {
                    try
                    {
                        glControl.MakeCurrent();
                        if (_meshVbo == 0) UploadMeshToGl();
                        if (_meshVbo != 0)
                        {
                            GL.BindBuffer(BufferTarget.ArrayBuffer, _meshVbo);
                            GL.BufferSubData(BufferTarget.ArrayBuffer, IntPtr.Zero, _animatedInterleaved.Length * sizeof(float), _animatedInterleaved);
                            GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
                        }
                    }
                    catch { }
                }
            }
        }

        private void BrowseModelFile()
        {
            using var ofd = new OpenFileDialog
            {
                Title = Localization.Tr("rig_dlg_choose_model", "Sélectionner un modèle 3D pour le Rigging UO"),
                Filter = "Modèles 3D (*.fbx;*.glb;*.gltf;*.obj;*.char;*.grn;*.dae)|*.fbx;*.glb;*.gltf;*.obj;*.char;*.grn;*.dae|GLB/glTF (*.glb;*.gltf)|*.glb;*.gltf|FBX (*.fbx)|*.fbx|OBJ (*.obj)|*.obj|Character UO (*.char)|*.char|Granny (*.grn)|*.grn|Tous (*.*)|*.*",
                InitialDirectory = !string.IsNullOrEmpty(_currentModelPath) ? Path.GetDirectoryName(_currentModelPath) : _outFolder
            };

            if (ofd.ShowDialog(this) == DialogResult.OK)
            {
                LoadModelFile(ofd.FileName);
            }
        }

        private void LoadFromLiveMeshes(List<LoadedMesh> meshes)
        {
            try
            {
                _liveMeshes = meshes;
                _rawParts.Clear();

                var meshWithBones = meshes.OrderByDescending(m => m.Bones?.Count ?? 0).FirstOrDefault(m => m.Bones != null && m.Bones.Count > 0);
                if (meshWithBones != null && meshWithBones.Bones.Count > 0)
                {
                    string pathHint = !string.IsNullOrEmpty(_currentModelPath) ? _currentModelPath : meshWithBones.SourcePath;
                    ApplyExistingRig(meshWithBones.Bones, pathHint);
                }
                else if (_refBones == null || _refBones.Count == 0)
                {
                    LoadReferenceBones();
                }

                int totalVerts = 0;
                int totalFaces = 0;

                foreach (var lm in meshes)
                {
                    if (lm.Hidden) continue;
                    if (lm.BaseVertices == null || lm.BaseVertices.Length == 0) continue;

                    int vCount = lm.BaseVertices.Length;
                    var skinList = new List<VertexInfluence[]>();

                    for (int i = 0; i < vCount; i++)
                    {
                        if (lm.Skin != null && i < lm.Skin.Length && lm.Skin[i] != null && lm.Skin[i].Length > 0)
                        {
                            var oldInfs = lm.Skin[i];
                            if (lm.Bones != null && lm.Bones.Count > 0 && _refBones != null && _refBones.Count > 0)
                            {
                                var remapped = new List<VertexInfluence>();
                                foreach (var inf in oldInfs)
                                {
                                    if (inf.BoneId >= 0 && inf.BoneId < lm.Bones.Count)
                                    {
                                        string bName = lm.Bones[inf.BoneId].Name;
                                        int masterId = _refBones.FindIndex(rb => string.Equals(rb.Name, bName, StringComparison.OrdinalIgnoreCase));
                                        if (masterId >= 0)
                                        {
                                            remapped.Add(new VertexInfluence { BoneId = masterId, Weight = inf.Weight });
                                        }
                                        else if (inf.BoneId < _refBones.Count)
                                        {
                                            remapped.Add(inf);
                                        }
                                    }
                                }
                                skinList.Add(remapped.Count > 0 ? remapped.ToArray() : oldInfs);
                            }
                            else
                            {
                                skinList.Add(oldInfs);
                            }
                        }
                        else
                        {
                            skinList.Add(Array.Empty<VertexInfluence>());
                        }
                    }

                    var norms = new Vector3[vCount];
                    for (int i = 0; i < vCount; i++) norms[i] = Vector3.UnitZ;
                    if (lm.BaseCornerNormals != null && lm.Indices != null)
                    {
                        for (int ci = 0; ci < lm.Indices.Length; ci++)
                        {
                            int vi = lm.Indices[ci];
                            if (vi >= 0 && vi < vCount && ci < lm.BaseCornerNormals.Length)
                                norms[vi] = lm.BaseCornerNormals[ci];
                        }
                    }

                    // Expand per-corner UVs (lm.CornerUVs) into per-vertex UVs by splitting vertices
                    // at UV seams, so no texcoord is lost. Otherwise every UV collapses to (0,0)
                    // and the texture samples a single texel (the mesh looks plain gray).
                    bool hasCornerUV = lm.CornerUVs != null && lm.CornerUVs.Length == (lm.Indices?.Length ?? 0) && (lm.Indices?.Length ?? 0) > 0;

                    var vList = new List<Vector3>();
                    var nList = new List<Vector3>();
                    var uList = new List<Vector2>();
                    var iList = new List<int>();
                    var skinList2 = new List<VertexInfluence[]>();
                    var lookup = new Dictionary<(int, float, float), int>();

                    if (hasCornerUV)
                    {
                        for (int c = 0; c < lm.Indices.Length; c++)
                        {
                            int vi = lm.Indices[c];
                            if (vi < 0 || vi >= vCount) continue;
                            var uv = lm.CornerUVs[c];
                            var key = (vi, uv.X, uv.Y);
                            if (!lookup.TryGetValue(key, out int ni))
                            {
                                ni = vList.Count;
                                lookup[key] = ni;
                                vList.Add(lm.BaseVertices[vi]);
                                nList.Add(norms[vi]);
                                uList.Add(uv);
                                skinList2.Add(skinList[vi]);
                            }
                            iList.Add(ni);
                        }
                    }
                    else
                    {
                        var uvs = (lm.SourceMesh?.UVs != null && lm.SourceMesh.UVs.Count == vCount)
                            ? lm.SourceMesh.UVs.ToArray()
                            : Enumerable.Repeat(Vector2.Zero, vCount).ToArray();
                        for (int i = 0; i < vCount; i++)
                        {
                            vList.Add(lm.BaseVertices[i]);
                            nList.Add(norms[i]);
                            uList.Add(uvs[i]);
                            skinList2.Add(skinList[i]);
                        }
                        if (lm.Indices != null) iList.AddRange(lm.Indices);
                    }

                    var raw = new RawPartData
                    {
                        Name = !string.IsNullOrEmpty(lm.Name) ? lm.Name : $"Mesh_{_rawParts.Count + 1}",
                        MaterialName = string.Empty,
                        Color = lm.MeshColor,
                        TextureName = !string.IsNullOrEmpty(lm.TextureName) ? lm.TextureName : (!string.IsNullOrEmpty(lm.TextureFilePath) ? Path.GetFileName(lm.TextureFilePath) : (_textureName ?? string.Empty)),
                        NormalMapName = !string.IsNullOrEmpty(lm.NormalMapName) ? lm.NormalMapName : (!string.IsNullOrEmpty(lm.NormalMapFilePath) ? Path.GetFileName(lm.NormalMapFilePath) : (_normalMapName ?? string.Empty)),
                        RawVertices = vList.ToArray(),
                        RawNormals = nList.ToArray(),
                        UVs = uList.ToArray(),
                        Indices = iList.ToArray(),
                        Skin = skinList2.ToArray()
                    };
                    _rawParts.Add(raw);

                    totalVerts += vList.Count;
                    totalFaces += iList.Count / 3;
                }

                if (_rawParts.Count == 0) return;

                if (string.IsNullOrEmpty(_currentModelPath))
                {
                    _currentModelPath = meshes.FirstOrDefault(m => !string.IsNullOrEmpty(m.SourcePath))?.SourcePath;
                }
                string? liveTex = meshes.FirstOrDefault(m => !string.IsNullOrEmpty(m.TextureFilePath))?.TextureFilePath
                                  ?? meshes.FirstOrDefault(m => !string.IsNullOrEmpty(m.TextureName))?.TextureName;
                if (!string.IsNullOrEmpty(liveTex))
                {
                    _textureName = Path.GetFileName(liveTex);
                }
                else
                {
                    _textureName = meshes.FirstOrDefault(m => !string.IsNullOrEmpty(m.TextureName))?.TextureName;
                }
                string fn = !string.IsNullOrEmpty(_currentModelPath) ? Path.GetFileName(_currentModelPath) : "Scène UOFiddler active";

                string partNames = string.Join(", ", _rawParts.Take(4).Select(p => p.Name));
                if (_rawParts.Count > 4) partNames += "...";

                lblModelInfo.Text = $"Modèle actif : {fn}\n" +
                                    $"Meshs ({_rawParts.Count}) : {partNames}\n" +
                                    $"Sommets : {totalVerts:N0} | Faces : {totalFaces:N0}";

                _scale = 1.0f;
                nudScale.Value = 1.0m;
                _rotX = 0f; _rotY = 0f; _rotZ = 0f;
                _offset = Vector3.Zero;
                _mirrorX = false;

                RebakeModelTransform();

                if (meshWithBones == null)
                {
                    if (_refBones != null && _refBones.Count > 0)
                    {
                        _liveOriginalBones = new List<GrannyBone>(_refBones);
                        InitMarkersFromLiveBones(_refBones);
                    }
                    else
                    {
                        AutoPlaceMixamoLandmarks();
                    }
                }

                EnsurePreviewModel();
                PopulateTestAnimations();
                glControl.Invalidate();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erreur chargement scène active : " + ex.Message, "Auto-Rig Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static bool CheckGltfHasBones(string path, Scene scene)
        {
            try
            {
                if (scene?.RootNode != null)
                {
                    bool HasBoneNode(Node n)
                    {
                        string name = n.Name ?? "";
                        if (name.StartsWith("Bip01", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("master_", StringComparison.OrdinalIgnoreCase) ||
                            name.IndexOf("mixamorig", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("pelvis", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("spine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("bone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("joint", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                        foreach (var c in n.Children)
                            if (HasBoneNode(c)) return true;
                        return false;
                    }
                    if (HasBoneNode(scene.RootNode)) return true;
                }

                if (File.Exists(path))
                {
                    byte[] file = File.ReadAllBytes(path);
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    string json = string.Empty;
                    if (ext == ".glb" && file.Length > 20 && file[0] == 0x67 && file[1] == 0x6C && file[2] == 0x54 && file[3] == 0x46)
                    {
                        int pos = 12;
                        while (pos + 8 <= file.Length)
                        {
                            int len = BitConverter.ToInt32(file, pos);
                            uint type = BitConverter.ToUInt32(file, pos + 4);
                            if (type == 0x4E4F534A)
                            {
                                json = System.Text.Encoding.UTF8.GetString(file, pos + 8, len);
                                break;
                            }
                            pos += 8 + len;
                        }
                    }
                    else if (ext == ".gltf")
                    {
                        json = System.Text.Encoding.UTF8.GetString(file);
                    }

                    if (!string.IsNullOrEmpty(json) && json.IndexOf("\"skins\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private void LoadModelFile(string filePath)
        {
            try
            {
                _currentModelPath = filePath;
                _adaptedVertices = null;
                _adaptedNormals = null;
                _unadaptedBaseVertices = null;
                _unadaptedBaseNormals = null;
                _liveDeformMeshWithBones = false;
                if (chkLiveDeform != null) chkLiveDeform.Checked = false;
                string fn = Path.GetFileName(filePath);
                string ext = Path.GetExtension(filePath).ToLowerInvariant();

                // 1) Is it a .char file?
                if (ext == ".char")
                {
                    var model = GrannyModelFile.Load(filePath);
                    if (model != null && model.Parts.Count > 0)
                    {
                        _rawParts.Clear();
                        int totalVerts = 0;
                        int totalFaces = 0;

                        foreach (var part in model.Parts)
                        {
                            _rawParts.Add(new RawPartData
                            {
                                Name = !string.IsNullOrEmpty(part.Name) ? part.Name : $"Mesh_{_rawParts.Count + 1}",
                                MaterialName = part.MaterialName,
                                Color = part.Color,
                                TextureName = part.TextureName,
                                NormalMapName = part.NormalMapName,
                                RawVertices = (Vector3[])part.Vertices.Clone(),
                                RawNormals = part.Normals != null ? (Vector3[])part.Normals.Clone() : Enumerable.Repeat(Vector3.UnitZ, part.Vertices.Length).ToArray(),
                                UVs = part.UVs != null ? (Vector2[])part.UVs.Clone() : Enumerable.Repeat(Vector2.Zero, part.Vertices.Length).ToArray(),
                                Indices = part.Indices != null ? (int[])part.Indices.Clone() : Array.Empty<int>(),
                                Skin = part.Skin != null ? (VertexInfluence[][])part.Skin.Clone() : null
                            });
                            totalVerts += part.Vertices.Length;
                            totalFaces += (part.Indices?.Length ?? 0) / 3;
                        }

                        _textureName = model.Parts.FirstOrDefault(p => !string.IsNullOrEmpty(p.TextureName))?.TextureName;
                        _scale = 1.0f; nudScale.Value = 1.0m;
                        _rotX = 0f; _rotY = 0f; _rotZ = 0f; _offset = Vector3.Zero; _mirrorX = false;

                        string partNames = string.Join(", ", _rawParts.Take(4).Select(p => p.Name));
                        if (_rawParts.Count > 4) partNames += "...";

                        lblModelInfo.Text = $"Fichier : {fn}\n" +
                                            $"Meshs ({_rawParts.Count}) : {partNames}\n" +
                                            $"Sommets : {totalVerts:N0} | Faces : {totalFaces:N0} (Character UO)";

                        _previewModel = model;
                        RebakeModelTransform();
                        if (model.Bones != null && model.Bones.Count > 0)
                        {
                            ApplyExistingRig(model.Bones, filePath);
                        }
                        else
                        {
                            _hasImportedRig = false;
                            _isInternalSkeletonSwitch = true;
                            if (fn.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0)
                                rbFemale.Checked = true;
                            else
                                rbMale.Checked = true;
                            _isInternalSkeletonSwitch = false;
                            AutoPlaceMixamoLandmarks();
                        }
                        EnsurePreviewModel();
                        PopulateTestAnimations();
                        glControl.Invalidate();
                        return;
                    }
                }

                // 2) Is it a .grn file?
                if (ext == ".grn")
                {
                    var parser = new GrannyFormatParser();
                    if (parser.Load(filePath) && parser.Meshes.Count > 0)
                    {
                        if (parser.Bones != null && parser.Bones.Count > 0)
                        {
                            ApplyExistingRig(parser.Bones, filePath);
                            if (_refBones == null || _refBones.Count == 0)
                                _refBones = new List<GrannyBone>(parser.Bones);
                        }
                        else if (_refBones == null || _refBones.Count == 0)
                        {
                            LoadReferenceBones();
                        }

                        var boneRemap = new Dictionary<int, int>();
                        if (parser.Bones != null && parser.Bones.Count > 0 && _refBones != null)
                        {
                            for (int pb = 0; pb < parser.Bones.Count; pb++)
                            {
                                int rIdx = _refBones.FindIndex(rb => string.Equals(rb.Name, parser.Bones[pb].Name, StringComparison.OrdinalIgnoreCase));
                                boneRemap[pb] = rIdx >= 0 ? rIdx : (pb < _refBones.Count ? pb : 0);
                            }
                        }

                        string? grnTex = parser.TextureName;
                        if (string.IsNullOrEmpty(grnTex))
                        {
                            string creature = Granny3DControl.DeriveCreature(Path.GetFileNameWithoutExtension(filePath));
                            string mapsPath = Path.Combine(_basePath, "Maps");
                            if (!Directory.Exists(mapsPath)) mapsPath = Granny3DControl.MapsPath;
                            if (Directory.Exists(mapsPath))
                            {
                                string tga = Path.Combine(mapsPath, creature + ".tga");
                                if (File.Exists(tga)) grnTex = Path.GetFileName(tga);
                            }
                        }
                        _textureName = grnTex;

                        _rawParts.Clear();
                        int totalVerts = 0;
                        int totalFaces = 0;

                        foreach (var m in parser.Meshes)
                        {
                            int vCount = m.Vertices.Count;
                            var sList = new List<VertexInfluence[]>();
                            for (int i = 0; i < vCount; i++)
                            {
                                if (m.Skin != null && i < m.Skin.Count && m.Skin[i] != null && m.Skin[i].Length > 0)
                                {
                                    var infs = m.Skin[i];
                                    var remapped = new VertexInfluence[infs.Length];
                                    for (int k = 0; k < infs.Length; k++)
                                    {
                                        int targetBone = boneRemap.TryGetValue(infs[k].BoneId, out int rb) ? rb : infs[k].BoneId;
                                        remapped[k] = new VertexInfluence { BoneId = targetBone, Weight = infs[k].Weight };
                                    }
                                    sList.Add(remapped);
                                }
                                else
                                {
                                    sList.Add(Array.Empty<VertexInfluence>());
                                }
                            }

                            // Granny stores UVs per CORNER (via UVIndices), not per vertex. Expand them
                            // into per-vertex UVs by splitting vertices at UV seams so no texcoord is lost
                            // (otherwise every UV collapses to (0,0) and the texture reads a single texel).
                            bool hasCornerUV = m.UVIndices != null && m.UVIndices.Count == m.Indices.Count && m.UVs != null && m.UVs.Count > 0;
                            bool hasPerVertexUV = m.UVs != null && m.UVs.Count == vCount;

                            var vList = new List<Vector3>();
                            var uList = new List<Vector2>();
                            var iList = new List<int>();
                            var skinList = new List<VertexInfluence[]>();
                            var lookup = new Dictionary<(int, float, float), int>();

                            for (int c = 0; c < m.Indices.Count; c++)
                            {
                                int vi = m.Indices[c];
                                if (vi < 0 || vi >= vCount) continue;
                                float u = 0f, v = 0f;
                                if (hasCornerUV && c < m.UVIndices.Count)
                                {
                                    int ui = m.UVIndices[c];
                                    if (ui >= 0 && ui < m.UVs.Count) { u = m.UVs[ui].X; v = m.UVs[ui].Y; }
                                }
                                else if (hasPerVertexUV) { u = m.UVs[vi].X; v = m.UVs[vi].Y; }

                                var key = (vi, u, v);
                                if (!lookup.TryGetValue(key, out int ni))
                                {
                                    ni = vList.Count;
                                    lookup[key] = ni;
                                    vList.Add(m.Vertices[vi]);
                                    uList.Add(new Vector2(u, v));
                                    skinList.Add(sList[vi]);
                                }
                                iList.Add(ni);
                            }

                            _rawParts.Add(new RawPartData
                            {
                                Name = $"Mesh_{_rawParts.Count + 1}",
                                MaterialName = string.Empty,
                                Color = new Vector3(0.72f, 0.66f, 0.55f),
                                TextureName = _textureName ?? string.Empty,
                                RawVertices = vList.ToArray(),
                                RawNormals = Enumerable.Repeat(Vector3.UnitZ, vList.Count).ToArray(),
                                UVs = uList.ToArray(),
                                Indices = iList.ToArray(),
                                Skin = skinList.ToArray()
                            });

                            totalVerts += vList.Count;
                            totalFaces += iList.Count / 3;
                        }

                        _textureName = parser.TextureName;
                        _scale = 1.0f; nudScale.Value = 1.0m;
                        _rotX = 0f; _rotY = 0f; _rotZ = 0f; _offset = Vector3.Zero; _mirrorX = false;

                        string partNames = string.Join(", ", _rawParts.Take(4).Select(p => p.Name));
                        if (_rawParts.Count > 4) partNames += "...";

                        lblModelInfo.Text = $"Fichier : {fn}\n" +
                                            $"Meshs ({_rawParts.Count}) : {partNames}\n" +
                                            $"Sommets : {totalVerts:N0} | Faces : {totalFaces:N0} (Granny UO)";

                        var bonesToUse = (_refBones != null && _refBones.Count > 0) ? _refBones : parser.Bones;
                        _previewModel = new GrannyModelFile
                        {
                            Name = Path.GetFileNameWithoutExtension(filePath),
                            Bones = new List<GrannyBone>()
                        };
                        for (int i = 0; i < bonesToUse.Count; i++)
                        {
                            var b = bonesToUse[i];
                            _previewModel.Bones.Add(new GrannyBone
                            {
                                Id = i,
                                ParentId = b.ParentId,
                                Name = b.Name,
                                LocalPosition = b.LocalPosition,
                                LocalRotation = b.LocalRotation,
                                LocalScaleShear = b.LocalScaleShear,
                                InverseBindMatrix = b.InverseBindMatrix
                            });
                        }

                        RebakeModelTransform();
                        if (_previewModel.Bones == null || _previewModel.Bones.Count == 0)
                        {
                            _hasImportedRig = false;
                            _isInternalSkeletonSwitch = true;
                            if (fn.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0)
                                rbFemale.Checked = true;
                            else
                                rbMale.Checked = true;
                            _isInternalSkeletonSwitch = false;
                            AutoPlaceMixamoLandmarks();
                        }
                        EnsurePreviewModel();
                        PopulateTestAnimations();
                        glControl.Invalidate();
                        return;
                    }
                }

                var ctx = new AssimpContext();
                var scene = ctx.ImportFile(filePath,
                    PostProcessSteps.Triangulate |
                    PostProcessSteps.JoinIdenticalVertices |
                    PostProcessSteps.GenerateSmoothNormals);
                if (scene == null)
                {
                    MessageBox.Show("Impossible de charger le fichier 3D.", "Erreur 3D", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (scene.MeshCount == 0)
                {
                    if (scene.AnimationCount > 0)
                    {
                        var ask = MessageBox.Show(
                            $"Le fichier '{fn}' ne contient aucun mesh 3D, mais contient {scene.AnimationCount} animation(s) Mixamo (téléchargé 'Without Skin').\n\n" +
                            "Souhaitez-vous charger cette animation dans les actions de test pour voir bouger votre modèle actuel ?",
                            "Animation Mixamo Détectée",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question);
                        if (ask == DialogResult.Yes)
                        {
                            var bonesForRetarget = (_previewModel != null && _previewModel.Bones.Count > 0) ? _previewModel.Bones : _refBones;
                            string aErr = null;
                            if (bonesForRetarget != null && MixamoRetarget.TryImport(filePath, bonesForRetarget, Path.GetFileNameWithoutExtension(filePath), out var anim, out aErr) && anim != null)
                            {
                                var item = new AnimTestItem
                                {
                                    DisplayName = $"🎬 [Action FBX] {Path.GetFileNameWithoutExtension(filePath)}",
                                    FilePath = filePath,
                                    PreloadedAnim = anim
                                };
                                cbAnimTest.Items.Insert(0, item);
                                cbAnimTest.SelectedIndex = 0;
                                if (!_isPlayingAnim) TogglePlayAnimation();
                            }
                            else
                            {
                                MessageBox.Show("Impossible de retargeter l'animation : " + (aErr ?? "erreur inconnue"), "Erreur Animation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }
                    }
                    else
                    {
                        MessageBox.Show($"Le fichier '{fn}' ne contient aucun mesh 3D ni animation.", "Modèle vide", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    return;
                }

                bool hasBones = scene.Meshes.Any(m => m.HasBones && m.BoneCount > 0);
                if (!hasBones && (ext == ".glb" || ext == ".gltf"))
                {
                    hasBones = CheckGltfHasBones(filePath, scene);
                }

                if (ext == ".fbx" || ((ext == ".glb" || ext == ".gltf") && hasBones))
                {
                    if (MixamoCharacterImport.TryImport(filePath, _outFolder, _refPath, out var importedModel, out string importErr) && importedModel != null && importedModel.Parts.Count > 0)
                    {
                        _previewModel = importedModel;
                        _rawParts.Clear();
                        int totalVerts = 0;
                        int totalFaces = 0;

                        foreach (var part in importedModel.Parts)
                        {
                            _rawParts.Add(new RawPartData
                            {
                                Name = !string.IsNullOrEmpty(part.Name) ? part.Name : $"Mesh_{_rawParts.Count + 1}",
                                MaterialName = part.MaterialName,
                                Color = part.Color,
                                TextureName = part.TextureName,
                                NormalMapName = part.NormalMapName,
                                RawVertices = (Vector3[])part.Vertices.Clone(),
                                RawNormals = part.Normals != null ? (Vector3[])part.Normals.Clone() : Enumerable.Repeat(Vector3.UnitZ, part.Vertices.Length).ToArray(),
                                UVs = part.UVs != null ? (Vector2[])part.UVs.Clone() : Enumerable.Repeat(Vector2.Zero, part.Vertices.Length).ToArray(),
                                Indices = part.Indices != null ? (int[])part.Indices.Clone() : Array.Empty<int>(),
                                Skin = part.Skin != null ? (VertexInfluence[][])part.Skin.Clone() : null
                            });
                            totalVerts += part.Vertices.Length;
                            totalFaces += (part.Indices?.Length ?? 0) / 3;
                        }

                        _textureName = importedModel.Parts.FirstOrDefault(p => !string.IsNullOrEmpty(p.TextureName))?.TextureName;
                        _scale = 1.0f; nudScale.Value = 1.0m;
                        _rotX = 0f; _rotY = 0f; _rotZ = 0f; _offset = Vector3.Zero; _mirrorX = false;

                        string partNames = string.Join(", ", _rawParts.Take(4).Select(p => p.Name));
                        if (_rawParts.Count > 4) partNames += "...";

                        lblModelInfo.Text = $"Fichier : {fn}\n" +
                                            $"Meshs ({_rawParts.Count}) : {partNames}\n" +
                                            $"Sommets : {totalVerts:N0} | Faces : {totalFaces:N0} {(hasBones ? "(FBX Rigged)" : "(FBX Mesh)")}";

                        RebakeModelTransform();
                        if (hasBones && importedModel.Bones != null && importedModel.Bones.Count > 0)
                        {
                            ApplyExistingRig(importedModel.Bones, filePath);
                        }
                        else
                        {
                            _liveOriginalBones = null;
                            _hasImportedRig = false;
                            _isInternalSkeletonSwitch = true;
                            if (fn.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0)
                                rbFemale.Checked = true;
                            else
                                rbMale.Checked = true;
                            _isInternalSkeletonSwitch = false;
                            AutoPlaceMixamoLandmarks();
                        }
                        EnsurePreviewModel();
                        PopulateTestAnimations();
                        glControl.Invalidate();
                        return;
                    }
                }

                var nodes = new List<Node>();
                var nodeParent = new List<int>();
                void Collect(Node n, int par)
                {
                    int idx = nodes.Count;
                    nodes.Add(n);
                    nodeParent.Add(par);
                    foreach (var c in n.Children) Collect(c, idx);
                }
                Collect(scene.RootNode, -1);
                int nn = nodes.Count;
                var localMix = new Matrix4[nn];
                for (int i = 0; i < nn; i++)
                {
                    nodes[i].Transform.Decompose(out var sc, out var qq, out var tt);
                    localMix[i] = Matrix4.CreateScale(sc.X, sc.Y, sc.Z) *
                                  Matrix4.CreateFromQuaternion(new OpenTK.Mathematics.Quaternion(qq.X, qq.Y, qq.Z, qq.W)) *
                                  Matrix4.CreateTranslation(tt.X, tt.Y, tt.Z);
                }
                var wMix = new Matrix4[nn];
                for (int i = 0; i < nn; i++)
                {
                    int p = nodeParent[i];
                    wMix[i] = (p >= 0 && p < nn && p != i) ? localMix[i] * wMix[p] : localMix[i];
                }

                _rawParts.Clear();
                int totalVertsStatic = 0;
                int totalFacesStatic = 0;

                // Extraction des textures embarquées (GLB/GLTF/FBX) vers le dossier de sortie
                var embeddedTexMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    string texBase = Path.GetFileNameWithoutExtension(filePath);
                    string texDir = !string.IsNullOrEmpty(_outFolder) ? _outFolder : (Path.GetDirectoryName(filePath) ?? string.Empty);
                    for (int ti = 0; ti < scene.TextureCount; ti++)
                    {
                        var emb = scene.Textures[ti];
                        if (emb == null) continue;
                        string ext2 = (emb.HasCompressedData && emb.CompressedData != null && emb.CompressedData.Length >= 3 && emb.CompressedData[0] == 0xFF && emb.CompressedData[1] == 0xD8) ? ".jpg" : ".png";
                        string savedTex = $"{texBase}_tex{ti}{ext2}";
                        string fullTex = Path.Combine(texDir, savedTex);
                        if (!Directory.Exists(texDir)) Directory.CreateDirectory(texDir);
                        if (emb.IsCompressed && emb.CompressedData != null)
                        {
                            File.WriteAllBytes(fullTex, emb.CompressedData);
                        }
                        else if (emb.NonCompressedData != null && emb.Width > 0 && emb.Height > 0)
                        {
                            using var bmp = new System.Drawing.Bitmap(emb.Width, emb.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            for (int py = 0; py < emb.Height; py++)
                                for (int px = 0; px < emb.Width; px++)
                                {
                                    var t = emb.NonCompressedData[py * emb.Width + px];
                                    bmp.SetPixel(px, py, System.Drawing.Color.FromArgb(t.A, t.R, t.G, t.B));
                                }
                            savedTex = $"{texBase}_tex{ti}.png";
                            bmp.Save(Path.Combine(texDir, savedTex), System.Drawing.Imaging.ImageFormat.Png);
                        }
                        else continue;
                        embeddedTexMap[$"*{ti}"] = savedTex;
                    }
                }
                catch { }

                var bboxMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var bboxMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                for (int mi = 0; mi < scene.MeshCount; mi++)
                {
                    var m = scene.Meshes[mi];
                    Matrix4 mMat = Matrix4.Identity;
                    for (int ni = 0; ni < nn; ni++)
                    {
                        if (nodes[ni].MeshIndices != null && nodes[ni].MeshIndices.Contains(mi))
                        {
                            mMat = wMix[ni];
                            break;
                        }
                    }
                    foreach (var v in m.Vertices)
                    {
                        var wv = new Vector4(v.X, v.Y, v.Z, 1.0f) * mMat;
                        bboxMin.X = Math.Min(bboxMin.X, wv.X); bboxMin.Y = Math.Min(bboxMin.Y, wv.Y); bboxMin.Z = Math.Min(bboxMin.Z, wv.Z);
                        bboxMax.X = Math.Max(bboxMax.X, wv.X); bboxMax.Y = Math.Max(bboxMax.Y, wv.Y); bboxMax.Z = Math.Max(bboxMax.Z, wv.Z);
                    }
                }

                float rawH_X = Math.Abs(bboxMax.X - bboxMin.X);
                float rawH_Y = Math.Abs(bboxMax.Y - bboxMin.Y);
                float rawH_Z = Math.Abs(bboxMax.Z - bboxMin.Z);
                bool isZUp = rawH_Z > rawH_Y * 1.1f;

                float maxH = Math.Max(rawH_Y, rawH_Z);
                float initialScale = 1.0f;
                if (maxH > 500f) initialScale = 0.001f;
                else if (maxH > 20f) initialScale = 0.01f;
                else initialScale = 1.0f;

                for (int mi = 0; mi < scene.MeshCount; mi++)
                {
                    var mesh = scene.Meshes[mi];
                    if (mesh.VertexCount == 0 || mesh.FaceCount == 0) continue;

                    Matrix4 meshMat = Matrix4.Identity;
                    for (int ni = 0; ni < nn; ni++)
                    {
                        if (nodes[ni].MeshIndices != null && nodes[ni].MeshIndices.Contains(mi))
                        {
                            meshMat = wMix[ni];
                            break;
                        }
                    }

                    string mName = !string.IsNullOrEmpty(mesh.Name) ? mesh.Name : $"Mesh_{mi + 1}";
                    string texName = string.Empty;
                    string normalName = string.Empty;
                    string matName = string.Empty;
                    Vector3 partCol = new Vector3(0.72f, 0.66f, 0.55f);

                    if (mesh.MaterialIndex >= 0 && mesh.MaterialIndex < scene.MaterialCount)
                    {
                        var mat = scene.Materials[mesh.MaterialIndex];
                        matName = mat.Name ?? string.Empty;
                        var diff = mat.ColorDiffuse;
                        if (diff.R > 0.001f || diff.G > 0.001f || diff.B > 0.001f)
                            partCol = new Vector3(diff.R, diff.G, diff.B);
                        if (mat.HasTextureDiffuse && !string.IsNullOrEmpty(mat.TextureDiffuse.FilePath))
                        {
                            string tfp = mat.TextureDiffuse.FilePath;
                            if (embeddedTexMap.TryGetValue(tfp, out var mapped)) texName = mapped;
                            else texName = Path.GetFileName(tfp);
                        }
                        else if (embeddedTexMap.Count > 0)
                        {
                            // glTF : repli sur Unknown/Diffuse indice 0, puis sur l'unique texture embarquée
                            if (mat.GetMaterialTexture(TextureType.Unknown, 0, out var bcSlot) && embeddedTexMap.TryGetValue(bcSlot.FilePath ?? string.Empty, out var bcMapped))
                                texName = bcMapped;
                            else if (embeddedTexMap.Count == 1)
                                texName = embeddedTexMap.Values.First();
                            else
                                texName = embeddedTexMap.Values.First();
                        }

                        // Normal Map (Assimp TextureNormal / embeddedTexMap / normal_2k.png dans le dossier du modèle)
                        if (mat.HasTextureNormal && !string.IsNullOrEmpty(mat.TextureNormal.FilePath))
                        {
                            string nfp = mat.TextureNormal.FilePath;
                            if (embeddedTexMap.TryGetValue(nfp, out var nMapped)) normalName = nMapped;
                            else if (!nfp.StartsWith("*")) normalName = Path.GetFileName(nfp);
                        }
                    }

                    if (string.IsNullOrEmpty(normalName))
                    {
                        foreach (var kv in embeddedTexMap)
                        {
                            string kl = kv.Key.ToLowerInvariant();
                            string vl = kv.Value.ToLowerInvariant();
                            if (kl.Contains("normal") || kl.Contains("_nrm") || vl.Contains("normal") || vl.Contains("_nrm"))
                            {
                                normalName = kv.Value;
                                break;
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(normalName))
                    {
                        string srcDir = Path.GetDirectoryName(filePath) ?? string.Empty;
                        if (!string.IsNullOrEmpty(srcDir) && Directory.Exists(srcDir))
                        {
                            string[] diskNormals = { "normal_2k.png", "normal_4k.png", "normal_1k.png", "normal.png", "normal_2k.jpg", "normal.jpg" };
                            string? foundN = null;
                            foreach (var cand in diskNormals)
                            {
                                string full = Path.Combine(srcDir, cand);
                                if (File.Exists(full)) { foundN = full; break; }
                            }
                            if (foundN == null)
                            {
                                try
                                {
                                    foreach (var f in Directory.GetFiles(srcDir, "*.*"))
                                    {
                                        string fl = Path.GetFileName(f).ToLowerInvariant();
                                        if ((fl.EndsWith(".png") || fl.EndsWith(".jpg") || fl.EndsWith(".jpeg") || fl.EndsWith(".tga")) &&
                                            (fl.Contains("normal") || fl.Contains("_nrm")))
                                        {
                                            foundN = f;
                                            break;
                                        }
                                    }
                                }
                                catch { }
                            }
                            if (foundN != null)
                            {
                                string destDir = !string.IsNullOrEmpty(_outFolder) ? _outFolder : srcDir;
                                string destN = Path.GetFileNameWithoutExtension(filePath) + "_normal" + Path.GetExtension(foundN);
                                try
                                {
                                    if (!Directory.Exists(destDir)) Directory.CreateDirectory(destDir);
                                    File.Copy(foundN, Path.Combine(destDir, destN), true);
                                    normalName = destN;
                                }
                                catch { }
                            }
                        }
                    }

                    var pVerts = new Vector3[mesh.VertexCount];
                    var pNorms = new Vector3[mesh.VertexCount];
                    var pUVs = new Vector2[mesh.VertexCount];

                    for (int i = 0; i < mesh.VertexCount; i++)
                    {
                        var v = mesh.Vertices[i];
                        var vWorld = new Vector4(v.X, v.Y, v.Z, 1.0f) * meshMat;
                        if (isZUp)
                        {
                            pVerts[i] = new Vector3(vWorld.X * initialScale, vWorld.Y * initialScale, vWorld.Z * initialScale);
                            if (mesh.HasNormals)
                            {
                                var n = mesh.Normals[i];
                                var nw = new Vector4(n.X, n.Y, n.Z, 0.0f) * meshMat;
                                pNorms[i] = new Vector3(nw.X, nw.Y, nw.Z).Normalized();
                            }
                            else pNorms[i] = Vector3.UnitZ;
                        }
                        else
                        {
                            pVerts[i] = new Vector3(vWorld.X * initialScale, -vWorld.Z * initialScale, vWorld.Y * initialScale);
                            if (mesh.HasNormals)
                            {
                                var n = mesh.Normals[i];
                                var nw = new Vector4(n.X, n.Y, n.Z, 0.0f) * meshMat;
                                pNorms[i] = new Vector3(nw.X, -nw.Z, nw.Y).Normalized();
                            }
                            else pNorms[i] = Vector3.UnitZ;
                        }

                        if (mesh.HasTextureCoords(0))
                        {
                            var uv = mesh.TextureCoordinateChannels[0][i];
                            pUVs[i] = new Vector2(uv.X, 1.0f - uv.Y);
                        }
                        else pUVs[i] = Vector2.Zero;
                    }

                    var pIndices = new List<int>();
                    foreach (var face in mesh.Faces)
                    {
                        if (face.IndexCount == 3)
                        {
                            pIndices.Add(face.Indices[0]);
                            pIndices.Add(face.Indices[1]);
                            pIndices.Add(face.Indices[2]);
                        }
                    }

                    var pIdxArr = pIndices.ToArray();
                    var gCols = (mesh.HasVertexColors(0) || mesh.HasTextureCoords(0)) ? null : MixamoCharacterImport.GetGltfColorsForMesh(filePath, mesh);
                                        if (!mesh.HasTextureCoords(0) && string.IsNullOrEmpty(texName) && (mesh.HasVertexColors(0) || gCols != null) && MixamoCharacterImport.ConfirmBakeVertexColors(filePath))
                                        {
                                            string bakeDir = !string.IsNullOrEmpty(_outFolder) ? _outFolder : (Path.GetDirectoryName(filePath) ?? string.Empty);
                                            string bakeName = Path.GetFileNameWithoutExtension(filePath) + "_mesh" + mi + "_vcolor.png";
                                            VertexInfluence[][] bSkin = null;
                                            var bf = partCol == new Vector3(0.72f, 0.66f, 0.55f) ? Vector3.One : partCol;
                                            if (MixamoCharacterImport.BakeVertexColorTexture(mesh, bf, ref pVerts, ref pNorms, ref pUVs, ref pIdxArr,
                                                    ref bSkin, Path.Combine(bakeDir, bakeName), gCols))
                        {
                            texName = bakeName;
                            partCol = Vector3.One;
                        }
                    }

                    _rawParts.Add(new RawPartData
                    {
                        Name = mName,
                        MaterialName = matName,
                        Color = partCol,
                        TextureName = texName,
                        NormalMapName = normalName,
                        RawVertices = pVerts,
                        RawNormals = pNorms,
                        UVs = pUVs,
                        Indices = pIdxArr,
                        Skin = null
                    });

                    totalVertsStatic += mesh.VertexCount;
                    totalFacesStatic += mesh.FaceCount;
                }

                if (_rawParts.Count == 0) return;

                string staticPartNames = string.Join(", ", _rawParts.Take(4).Select(p => p.Name));
                if (_rawParts.Count > 4) staticPartNames += "...";

                lblModelInfo.Text = $"Fichier : {fn}\n" +
                                    $"Meshs ({_rawParts.Count}) : {staticPartNames}\n" +
                                    $"Sommets : {totalVertsStatic:N0} | Faces : {totalFacesStatic:N0} (Statique Assimp)";

                chkForceAutoSkin.Checked = true;
                _scale = 1.0f;
                nudScale.Value = 1.0m;
                _mirrorX = false;
                _offset = Vector3.Zero;

                if (!isZUp)
                {
                    _rotX = 90f; _rotY = 0f; _rotZ = 0f;
                }
                else
                {
                    _rotX = 0f; _rotY = 0f; _rotZ = 0f;
                }

                RebakeModelTransform();
                AutoCenterAndGround();
                AutoScaleToSkeleton();
                _isInternalSkeletonSwitch = true;
                if (fn.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0)
                    rbFemale.Checked = true;
                else
                    rbMale.Checked = true;
                _isInternalSkeletonSwitch = false;
                AutoPlaceMixamoLandmarks();
                EnsurePreviewModel();
                PopulateTestAnimations();
                glControl.Invalidate();
            }
            catch (Exception ex)
            {
                if (_liveMeshes != null && _liveMeshes.Count > 0)
                {
                    LoadFromLiveMeshes(_liveMeshes);
                }
                else
                {
                    MessageBox.Show("Erreur lecture 3D : " + ex.Message, "Auto-Rig Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void AutoFitMarkersToMesh()
        {
            if (_baseVertices == null || _baseVertices.Length == 0) return;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            foreach (var v in _baseVertices)
            {
                minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
                minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);
            }

            float height = Math.Max(0.1f, maxZ - minZ);
            float midY = (minY + maxY) * 0.5f;
            float halfWidth = Math.Max(0.05f, (maxX - minX) * 0.5f);

            void SetPos(string bname, Vector3 pos)
            {
                var m = _markers.FirstOrDefault(x => string.Equals(x.BoneName, bname, StringComparison.OrdinalIgnoreCase));
                if (m != null) m.Position = pos;
            }

            SetPos("Bip01 Head", new Vector3(0.0f, midY, minZ + height * 0.88f));
            SetPos("Bip01 Neck", new Vector3(0.0f, midY, minZ + height * 0.82f));
            SetPos("Bip01 Spine2", new Vector3(0.0f, midY, minZ + height * 0.72f));
            SetPos("Bip01 Spine", new Vector3(0.0f, midY, minZ + height * 0.60f));
            SetPos("Bip01 Pelvis", new Vector3(0.0f, midY, minZ + height * 0.52f));

            float clavX = halfWidth * 0.25f;
            SetPos("Bip01 R Clavicle", new Vector3(-clavX, midY, minZ + height * 0.77f));
            SetPos("Bip01 L Clavicle", new Vector3(clavX, midY, minZ + height * 0.77f));

            float shoulderX = halfWidth * 0.45f;
            SetPos("Bip01 R UpperArm", new Vector3(-shoulderX, midY, minZ + height * 0.76f));
            SetPos("Bip01 L UpperArm", new Vector3(shoulderX, midY, minZ + height * 0.76f));

            float elbowX = halfWidth * 0.72f;
            SetPos("Bip01 R Forearm", new Vector3(-elbowX, midY, minZ + height * 0.74f));
            SetPos("Bip01 L Forearm", new Vector3(elbowX, midY, minZ + height * 0.74f));

            float handX = halfWidth * 0.95f;
            SetPos("Bip01 R Hand", new Vector3(-handX, midY, minZ + height * 0.73f));
            SetPos("Bip01 L Hand", new Vector3(handX, midY, minZ + height * 0.73f));

            float hipX = halfWidth * 0.22f;
            SetPos("Bip01 R Thigh", new Vector3(-hipX, midY, minZ + height * 0.48f));
            SetPos("Bip01 L Thigh", new Vector3(hipX, midY, minZ + height * 0.48f));

            SetPos("Bip01 R Calf", new Vector3(-hipX, midY + 0.01f, minZ + height * 0.27f));
            SetPos("Bip01 L Calf", new Vector3(hipX, midY + 0.01f, minZ + height * 0.27f));

            SetPos("Bip01 R Foot", new Vector3(-hipX * 0.9f, midY + 0.04f, minZ + height * 0.05f));
            SetPos("Bip01 L Foot", new Vector3(hipX * 0.9f, midY + 0.04f, minZ + height * 0.05f));

            _cameraTarget = new Vector3(0, midY, minZ + height * 0.5f);
            UpdateNudValues();
            glControl.Invalidate();
        }

        private void SetViewMode(RigViewMode mode)
        {
            _currentViewMode = mode;
            switch (mode)
            {
                case RigViewMode.Front:
                    _cameraYaw = 0f;
                    _cameraPitch = 0f;
                    _cameraPan = Vector3.Zero;
                    break;
                case RigViewMode.Profile:
                    _cameraYaw = 90f;
                    _cameraPitch = 0f;
                    _cameraPan = Vector3.Zero;
                    break;
                case RigViewMode.Back:
                    _cameraYaw = 180f;
                    _cameraPitch = 0f;
                    _cameraPan = Vector3.Zero;
                    break;
                case RigViewMode.Free3D:
                    _cameraYaw = 35f;
                    _cameraPitch = 15f;
                    _cameraPan = Vector3.Zero;
                    break;
            }
            UpdateViewButtonsUI();
            glControl.Invalidate();
        }

        private void UpdateViewButtonsUI()
        {
            Color activeBg = Color.FromArgb(20, 110, 80);
            Color normalBg = Color.FromArgb(45, 45, 48);

            if (btnVueFace != null) btnVueFace.BackColor = (_currentViewMode == RigViewMode.Front) ? activeBg : normalBg;
            if (btnVueProfil != null) btnVueProfil.BackColor = (_currentViewMode == RigViewMode.Profile) ? activeBg : normalBg;
            if (btnVueDos != null) btnVueDos.BackColor = (_currentViewMode == RigViewMode.Back) ? activeBg : normalBg;
            if (btnVue3D != null) btnVue3D.BackColor = (_currentViewMode == RigViewMode.Free3D) ? activeBg : normalBg;
        }

        private void UpdateNudValues()
        {
            if (_selectedMarkerIndex < 0 || _selectedMarkerIndex >= _markers.Count) return;
            _isUpdatingNud = true;
            try
            {
                var m = _markers[_selectedMarkerIndex];
                nudX.Value = (decimal)MathHelper.Clamp((float)Math.Round(m.Position.X, 3), (float)nudX.Minimum, (float)nudX.Maximum);
                nudY.Value = (decimal)MathHelper.Clamp((float)Math.Round(m.Position.Y, 3), (float)nudY.Minimum, (float)nudY.Maximum);
                nudZ.Value = (decimal)MathHelper.Clamp((float)Math.Round(m.Position.Z, 3), (float)nudZ.Minimum, (float)nudZ.Maximum);

                if (nudRoll != null)
                    nudRoll.Value = (decimal)MathHelper.Clamp((float)Math.Round(m.RotationDegrees.X, 1), (float)nudRoll.Minimum, (float)nudRoll.Maximum);
                if (nudPitch != null)
                    nudPitch.Value = (decimal)MathHelper.Clamp((float)Math.Round(m.RotationDegrees.Y, 1), (float)nudPitch.Minimum, (float)nudPitch.Maximum);
                if (nudYaw != null)
                    nudYaw.Value = (decimal)MathHelper.Clamp((float)Math.Round(m.RotationDegrees.Z, 1), (float)nudYaw.Minimum, (float)nudYaw.Maximum);
            }
            finally
            {
                _isUpdatingNud = false;
            }
        }

        private void OnNudChanged()
        {
            if (_isUpdatingNud || _isApplyingUndoRedo) return;
            if (_selectedMarkerIndex < 0 || _selectedMarkerIndex >= _markers.Count) return;

            RecordNudChange();

            var m = _markers[_selectedMarkerIndex];
            var newPos = new Vector3((float)nudX.Value, (float)nudY.Value, (float)nudZ.Value);
            var delta = newPos - m.Position;
            m.Position = newPos;

            if (chkSymmetry.Checked && !string.IsNullOrEmpty(m.SymmetricBoneName))
            {
                var sym = _markers.FirstOrDefault(x => string.Equals(x.BoneName, m.SymmetricBoneName, StringComparison.OrdinalIgnoreCase));
                if (sym != null)
                {
                    sym.Position = new Vector3(-m.Position.X, m.Position.Y, m.Position.Z);
                }
            }

            if (_selectedMarkerIndices.Count > 1)
            {
                foreach (int idx in _selectedMarkerIndices)
                {
                    if (idx >= 0 && idx < _markers.Count && idx != _selectedMarkerIndex)
                    {
                        var curM = _markers[idx];
                        curM.Position += delta;
                        if (chkSymmetry.Checked && !string.IsNullOrEmpty(curM.SymmetricBoneName))
                        {
                            int symIdx = _markers.FindIndex(x => string.Equals(x.BoneName, curM.SymmetricBoneName, StringComparison.OrdinalIgnoreCase));
                            if (symIdx >= 0 && !_selectedMarkerIndices.Contains(symIdx))
                            {
                                _markers[symIdx].Position = new Vector3(-curM.Position.X, curM.Position.Y, curM.Position.Z);
                            }
                        }
                    }
                }
            }

            EnsurePreviewModel();
            if (_liveDeformMeshWithBones && _currentTransformTarget != RigTransformTarget.Skeleton)
            {
                UpdateClothingAdaptationDeformation();
            }
            RefreshAnimatedPoseIfTesting();
            glControl.Invalidate();
        }

        private void OnNudRotChanged()
        {
            if (_isUpdatingNud || _isApplyingUndoRedo) return;
            if (_selectedMarkerIndex < 0 || _selectedMarkerIndex >= _markers.Count) return;

            RecordNudChange();

            var m = _markers[_selectedMarkerIndex];
            m.RotationDegrees = new Vector3((float)nudRoll.Value, (float)nudPitch.Value, (float)nudYaw.Value);

            if (chkSymmetry.Checked && !string.IsNullOrEmpty(m.SymmetricBoneName))
            {
                var sym = _markers.FirstOrDefault(x => string.Equals(x.BoneName, m.SymmetricBoneName, StringComparison.OrdinalIgnoreCase));
                if (sym != null)
                {
                    sym.RotationDegrees = new Vector3(-m.RotationDegrees.X, -m.RotationDegrees.Y, -m.RotationDegrees.Z);
                }
            }

            EnsurePreviewModel();
            if (_liveDeformMeshWithBones && _currentTransformTarget != RigTransformTarget.Skeleton)
            {
                UpdateClothingAdaptationDeformation();
            }
            RefreshAnimatedPoseIfTesting();
            glControl.Invalidate();
        }

        private void ApplyRollOffset(float deltaRoll)
        {
            if (_selectedMarkerIndex < 0 || _selectedMarkerIndex >= _markers.Count) return;
            CommitPendingNudUndo();
            PushUndoState($"Rotation {deltaRoll:+0;-0}°");

            var m = _markers[_selectedMarkerIndex];
            float newRoll = (m.RotationDegrees.X + deltaRoll) % 360f;
            if (newRoll > 180f) newRoll -= 360f;
            if (newRoll < -180f) newRoll += 360f;
            m.RotationDegrees = new Vector3(newRoll, m.RotationDegrees.Y, m.RotationDegrees.Z);

            if (chkSymmetry.Checked && !string.IsNullOrEmpty(m.SymmetricBoneName))
            {
                var sym = _markers.FirstOrDefault(x => string.Equals(x.BoneName, m.SymmetricBoneName, StringComparison.OrdinalIgnoreCase));
                if (sym != null)
                {
                    sym.RotationDegrees = new Vector3(-m.RotationDegrees.X, -m.RotationDegrees.Y, -m.RotationDegrees.Z);
                }
            }

            UpdateNudValues();
            EnsurePreviewModel();
            if (_liveDeformMeshWithBones && _currentTransformTarget != RigTransformTarget.Skeleton)
            {
                UpdateClothingAdaptationDeformation();
            }
            RefreshAnimatedPoseIfTesting();
            glControl.Invalidate();
        }

        private void SetRollExact(float targetRoll)
        {
            if (_selectedMarkerIndex < 0 || _selectedMarkerIndex >= _markers.Count) return;
            CommitPendingNudUndo();
            PushUndoState($"Rotation {targetRoll}°");

            var m = _markers[_selectedMarkerIndex];
            m.RotationDegrees = new Vector3(targetRoll, m.RotationDegrees.Y, m.RotationDegrees.Z);

            if (chkSymmetry.Checked && !string.IsNullOrEmpty(m.SymmetricBoneName))
            {
                var sym = _markers.FirstOrDefault(x => string.Equals(x.BoneName, m.SymmetricBoneName, StringComparison.OrdinalIgnoreCase));
                if (sym != null)
                {
                    sym.RotationDegrees = new Vector3(-m.RotationDegrees.X, -m.RotationDegrees.Y, -m.RotationDegrees.Z);
                }
            }

            UpdateNudValues();
            EnsurePreviewModel();
            if (_liveDeformMeshWithBones && _currentTransformTarget != RigTransformTarget.Skeleton)
            {
                UpdateClothingAdaptationDeformation();
            }
            RefreshAnimatedPoseIfTesting();
            glControl.Invalidate();
        }

        private void GenerateAndSaveCharacter()
        {
            if (_baseVertices == null || _baseVertices.Length == 0)
            {
                MessageBox.Show("Veuillez charger un modèle 3D valide avant de générer le rig.", "Génération Character UO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                Cursor = Cursors.WaitCursor;

                if (!_isSkeletonLockedToTarget)
                {
                    EnsurePreviewModel();
                }
                else
                {
                    // Si le squelette a été figé sur le corps cible (H_Male / H_Female),
                    // s'assurer que le squelette est STRICTEMENT celui du corps cible avec ses matrices exactes
                    if (_previewModel != null && _refBones != null && _refBones.Count > 0)
                    {
                        _previewModel.Bones = new List<GrannyBone>(_refBones.Count);
                        for (int bi = 0; bi < _refBones.Count; bi++)
                        {
                            var rb = _refBones[bi];
                            _previewModel.Bones.Add(new GrannyBone
                            {
                                Id = bi,
                                ParentId = rb.ParentId,
                                Name = rb.Name,
                                LocalPosition = rb.LocalPosition,
                                LocalRotation = rb.LocalRotation,
                                LocalScaleShear = rb.LocalScaleShear,
                                InverseBindMatrix = rb.InverseBindMatrix
                            });
                        }
                    }
                }

                string? err = null;
                GrannyModelFile? model = _previewModel;

                string ext = !string.IsNullOrEmpty(_currentModelPath) ? Path.GetExtension(_currentModelPath).ToLowerInvariant() : "";
                var customJoints = _markers.ToDictionary(m => m.BoneName, m => m.Position, StringComparer.OrdinalIgnoreCase);
                bool forceAuto = chkForceAutoSkin.Checked;

                if (model == null || model.Parts.Count == 0 || model.Bones.Count == 0)
                {
                    if ((ext == ".fbx" || ext == ".glb" || ext == ".gltf") && File.Exists(_currentModelPath) && !forceAuto)
                    {
                        MixamoCharacterImport.TryImport(_currentModelPath, _outFolder, _refPath, out model, out err, customJoints, forceAuto);
                    }
                }

                if (model == null)
                {
                    MessageBox.Show("Erreur lors de la génération du rig : " + (err ?? "inconnue"), "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                string othersFolder = Path.Combine(_basePath, "Others");
                if (!Directory.Exists(othersFolder)) Directory.CreateDirectory(othersFolder);
                if (string.IsNullOrEmpty(_outFolder) ||
                    _outFolder.IndexOf("Meshs custom", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    _outFolder.IndexOf("Mesh custom", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _outFolder = othersFolder;
                }

                if (!Directory.Exists(_outFolder)) Directory.CreateDirectory(_outFolder);
                string charName = !string.IsNullOrEmpty(_currentModelPath) ? Path.GetFileNameWithoutExtension(_currentModelPath) : "CustomRigModel";
                string charPath = Path.Combine(_outFolder, charName + GrannyModelFile.Extension);

                model.Name = charName;

                // S'assurer que les textures des parts sont renseignées et copiées dans _outFolder
                foreach (var part in model.Parts)
                {
                    if (string.IsNullOrEmpty(part.TextureName) && !string.IsNullOrEmpty(_textureName))
                    {
                        part.TextureName = _textureName;
                    }
                    else if (string.IsNullOrEmpty(part.TextureName) && !string.IsNullOrEmpty(_currentModelPath))
                    {
                        string creature = Granny3DControl.DeriveCreature(Path.GetFileNameWithoutExtension(_currentModelPath));
                        string mapsPath = Path.Combine(_basePath, "Maps");
                        if (!Directory.Exists(mapsPath)) mapsPath = Granny3DControl.MapsPath;
                        if (Directory.Exists(mapsPath))
                        {
                            string tga = Path.Combine(mapsPath, creature + ".tga");
                            if (File.Exists(tga)) part.TextureName = Path.GetFileName(tga);
                        }
                    }

                    if (!string.IsNullOrEmpty(part.TextureName))
                    {
                        string destTexPath = Path.Combine(_outFolder, part.TextureName);
                        if (!File.Exists(destTexPath))
                        {
                            string mapsPath = Path.Combine(_basePath, "Maps");
                            if (!Directory.Exists(mapsPath)) mapsPath = Granny3DControl.MapsPath;
                            string srcTga = Path.Combine(mapsPath, part.TextureName);
                            if (File.Exists(srcTga))
                            {
                                try { File.Copy(srcTga, destTexPath, true); } catch { }
                            }
                        }
                    }

                    // Normal Map : s'assurer qu'elle est renseignée et copiée dans _outFolder
                    if (string.IsNullOrEmpty(part.NormalMapName) && !string.IsNullOrEmpty(_normalMapName))
                    {
                        part.NormalMapName = _normalMapName;
                    }
                    if (!string.IsNullOrEmpty(part.NormalMapName))
                    {
                        string destNrmPath = Path.Combine(_outFolder, part.NormalMapName);
                        if (!File.Exists(destNrmPath))
                        {
                            string srcDir = !string.IsNullOrEmpty(_currentModelPath) ? (Path.GetDirectoryName(_currentModelPath) ?? string.Empty) : string.Empty;
                            string srcNrm = !string.IsNullOrEmpty(srcDir) ? Path.Combine(srcDir, part.NormalMapName) : string.Empty;
                            if (!string.IsNullOrEmpty(srcNrm) && File.Exists(srcNrm))
                            {
                                try { File.Copy(srcNrm, destNrmPath, true); } catch { }
                            }
                        }
                    }
                }

                if (!GrannyModelFile.Save(model, charPath))
                {
                    MessageBox.Show("Impossible d'enregistrer le fichier .char", "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                GeneratedCharPath = charPath;
                MessageBox.Show($"Character UO généré et adapté avec succès !\n\nFichier : {Path.GetFileName(charPath)}\nEmplacement : {charPath}", "Succès", MessageBoxButtons.OK, MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erreur : " + ex.Message, "Génération Character UO", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        // ==========================================
        // OPENGL RENDERING & SHADERS
        // ==========================================
        private void EnsureShaders()
        {
            if (_shaderMeshProg != 0) return;

            const string vsMesh = @"#version 330 core
layout(location=0) in vec3 aPos;
layout(location=1) in vec3 aNormal;
layout(location=2) in vec2 aUV;
layout(location=3) in vec3 aColor;
uniform mat4 uMvp;
out vec3 vNormal;
out vec3 vFragPos;
out vec3 vColor;
void main() {
    vNormal = aNormal;
    vFragPos = aPos;
    vColor = aColor;
    gl_Position = uMvp * vec4(aPos, 1.0);
}";

            const string fsMesh = @"#version 330 core
in vec3 vNormal;
in vec3 vFragPos;
in vec3 vColor;
uniform int uWireframe;
uniform int uUseHeatmap;
uniform float uAlpha;
uniform vec3 uCustomColor;
out vec4 FragColor;
void main() {
    if (uWireframe != 0) {
        FragColor = vec4(0.30, 0.85, 1.0, 0.95);
        return;
    }
    vec3 norm = normalize(vNormal);
    vec3 lightDir1 = normalize(vec3(0.5, 0.8, 1.0));
    vec3 lightDir2 = normalize(vec3(-0.5, -0.8, 0.5));
    float diff1 = max(dot(norm, lightDir1), 0.0);
    float diff2 = max(dot(norm, lightDir2), 0.0) * 0.4;
    vec3 ambient = vec3(0.25, 0.26, 0.28);
    vec3 baseColor = (uCustomColor.r > 0.01 || uCustomColor.g > 0.01 || uCustomColor.b > 0.01)
        ? uCustomColor
        : ((uUseHeatmap != 0) ? vColor : vec3(0.72, 0.72, 0.75));
    vec3 color = (ambient + diff1 + diff2) * baseColor;
    float alpha = (uAlpha > 0.001) ? uAlpha : 1.0;
    FragColor = vec4(color, alpha);
}";

            const string vsLine = @"#version 330 core
layout(location=0) in vec3 aPos;
uniform mat4 uMvp;
void main() {
    gl_Position = uMvp * vec4(aPos, 1.0);
}";

            const string fsLine = @"#version 330 core
uniform vec4 uColor;
out vec4 FragColor;
void main() {
    FragColor = uColor;
}";

            _shaderMeshProg = CompileProgram(vsMesh, fsMesh);
            _shaderLineProg = CompileProgram(vsLine, fsLine);
        }

        private int CompileProgram(string vs, string fs)
        {
            int p = GL.CreateProgram();
            int v = CompileShader(ShaderType.VertexShader, vs);
            int f = CompileShader(ShaderType.FragmentShader, fs);
            GL.AttachShader(p, v);
            GL.AttachShader(p, f);
            GL.LinkProgram(p);
            GL.DeleteShader(v);
            GL.DeleteShader(f);
            return p;
        }

        private int CompileShader(ShaderType type, string src)
        {
            int s = GL.CreateShader(type);
            GL.ShaderSource(s, src);
            GL.CompileShader(s);
            return s;
        }

        private void UploadMeshToGl()
        {
            if (_interleaved == null || _interleaved.Length == 0) return;

            if (!glControl.IsHandleCreated)
            {
                _meshNeedsUpload = true;
                return;
            }

            try
            {
                glControl.MakeCurrent();
                EnsureShaders();

                if (_meshVao == 0) _meshVao = GL.GenVertexArray();
                if (_meshVbo == 0) _meshVbo = GL.GenBuffer();

                GL.BindVertexArray(_meshVao);
                GL.BindBuffer(BufferTarget.ArrayBuffer, _meshVbo);
                GL.BufferData(BufferTarget.ArrayBuffer, _interleaved.Length * sizeof(float), _interleaved, BufferUsageHint.DynamicDraw);

                int stride = 8 * sizeof(float);
                GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, 0);
                GL.EnableVertexAttribArray(0);

                GL.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, 3 * sizeof(float));
                GL.EnableVertexAttribArray(1);

                GL.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, 6 * sizeof(float));
                GL.EnableVertexAttribArray(2);

                if (_colorVbo == 0) _colorVbo = GL.GenBuffer();
                GL.BindBuffer(BufferTarget.ArrayBuffer, _colorVbo);
                GL.BufferData(BufferTarget.ArrayBuffer, _meshVertexCount * 3 * sizeof(float), IntPtr.Zero, BufferUsageHint.DynamicDraw);
                GL.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), 0);
                GL.EnableVertexAttribArray(3);

                GL.BindVertexArray(0);
                GL.BindBuffer(BufferTarget.ArrayBuffer, 0);

                if (chkHeatmap != null && chkHeatmap.Checked)
                {
                    UpdateHeatmapColors();
                }
            }
            catch { }
        }

        private void GlControl_Paint(object? sender, PaintEventArgs e)
        {
            if (!glControl.IsHandleCreated || glControl.Width <= 0 || glControl.Height <= 0) return;

            try
            {
                glControl.MakeCurrent();
                EnsureShaders();

                if (_meshNeedsUpload)
                {
                    _meshNeedsUpload = false;
                    UploadMeshToGl();
                }

                GL.Viewport(0, 0, glControl.Width, glControl.Height);
                GL.ClearColor(0.12f, 0.12f, 0.14f, 1.0f);
                GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
                GL.Enable(EnableCap.DepthTest);
                GL.Enable(EnableCap.CullFace);
                GL.CullFace(TriangleFace.Back);

            float aspect = (float)glControl.Width / Math.Max(1, glControl.Height);
            Matrix4 proj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(45f), aspect, CamNear, CamFar);

            float radYaw = MathHelper.DegreesToRadians(_cameraYaw);
            float radPitch = MathHelper.DegreesToRadians(_cameraPitch);

            Vector3 eyeOffset = new Vector3(
                _cameraDist * MathF.Sin(radYaw) * MathF.Cos(radPitch),
                -_cameraDist * MathF.Cos(radYaw) * MathF.Cos(radPitch),
                _cameraDist * MathF.Sin(radPitch)
            );
            Vector3 eye = _cameraTarget + _cameraPan + eyeOffset;
            Matrix4 view = Matrix4.LookAt(eye, _cameraTarget + _cameraPan, Vector3.UnitZ);
            Matrix4 mvp = view * proj;

            // 1. Draw Ground Grid
            DrawGrid(mvp);

            // 2. Draw Ghost Target Body (in Adaptation Mode or Ghost mode)
            if ((_isClothingAdaptMode || _showGhostSkeleton) && _showGhostTargetBody && _ghostVao != 0 && _ghostVertexCount > 0)
            {
                GL.Enable(EnableCap.Blend);
                GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
                GL.DepthMask(false);
                GL.Disable(EnableCap.CullFace);

                GL.UseProgram(_shaderMeshProg);
                int uMvpGhost = GL.GetUniformLocation(_shaderMeshProg, "uMvp");
                int uWireGhost = GL.GetUniformLocation(_shaderMeshProg, "uWireframe");
                int uHeatGhost = GL.GetUniformLocation(_shaderMeshProg, "uUseHeatmap");
                int uAlphaGhost = GL.GetUniformLocation(_shaderMeshProg, "uAlpha");
                int uColGhost = GL.GetUniformLocation(_shaderMeshProg, "uCustomColor");

                GL.UniformMatrix4(uMvpGhost, false, ref mvp);
                if (uWireGhost >= 0) GL.Uniform1(uWireGhost, 0);
                if (uHeatGhost >= 0) GL.Uniform1(uHeatGhost, 0);
                if (uAlphaGhost >= 0) GL.Uniform1(uAlphaGhost, 0.35f);
                if (uColGhost >= 0) GL.Uniform3(uColGhost, 0.25f, 0.70f, 0.95f);

                GL.BindVertexArray(_ghostVao);
                GL.DrawArrays(OpenTK.Graphics.OpenGL.PrimitiveType.Triangles, 0, _ghostVertexCount);
                GL.BindVertexArray(0);

                if (uAlphaGhost >= 0) GL.Uniform1(uAlphaGhost, 1.0f);
                if (uColGhost >= 0) GL.Uniform3(uColGhost, 0.0f, 0.0f, 0.0f);

                GL.DepthMask(true);
                GL.Disable(EnableCap.Blend);
                GL.Enable(EnableCap.CullFace);
            }

            // 3. Draw 3D Character Mesh
            if (chkShowMesh.Checked && _meshVao != 0 && _meshVertexCount > 0)
            {
                DrawMeshVAO(mvp);
            }

            // 4. Draw Skeleton Bone Lines & Markers
            if (chkShowSkeleton.Checked)
            {
                DrawSkeletonLines(mvp);
                DrawJointMarkers(mvp);
            }

            // Draw Ghost Skeleton
            if (_showGhostSkeleton && _ghostRefBones != null && _ghostRefBones.Count > 0)
            {
                DrawGhostSkeleton(mvp);
            }

            // 5. Draw 3D Weight Brush Cursor
            if (chkWeightBrush != null && chkWeightBrush.Checked && _hasBrush3DHit)
            {
                float r = (float)nudBrushRadius.Value;
                DrawBrushRing(mvp, _brush3DPos, r, new Vector4(1.0f, 0.85f, 0.1f, 0.95f));
                if (chkBrushMirror != null && chkBrushMirror.Checked)
                {
                    Vector3 mirrorPos = new Vector3(-_brush3DPos.X, _brush3DPos.Y, _brush3DPos.Z);
                    if (_isAnimTesting && _animBaseVertices != null && _brushClosestVertex >= 0)
                    {
                        int vSym = GetSymmetricVertexIndex(_brushClosestVertex);
                        if (vSym >= 0 && vSym < _animBaseVertices.Length)
                        {
                            mirrorPos = _animBaseVertices[vSym];
                        }
                    }
                    DrawBrushRing(mvp, mirrorPos, r, new Vector4(0.3f, 0.85f, 1.0f, 0.75f));
                }
            }

            // 6. Draw 2D Marquee Selection Box
            if (_isBoxSelecting)
            {
                DrawScreenSelectionBox();
            }

            glControl.SwapBuffers();
            }
            catch { }
        }

        private void DrawMeshVAO(Matrix4 mvp)
        {
            GL.UseProgram(_shaderMeshProg);
            int uMvp = GL.GetUniformLocation(_shaderMeshProg, "uMvp");
            int uWire = GL.GetUniformLocation(_shaderMeshProg, "uWireframe");
            int uHeat = GL.GetUniformLocation(_shaderMeshProg, "uUseHeatmap");
            int uAlpha = GL.GetUniformLocation(_shaderMeshProg, "uAlpha");
            int uCustomCol = GL.GetUniformLocation(_shaderMeshProg, "uCustomColor");
            GL.UniformMatrix4(uMvp, false, ref mvp);

            if (uAlpha >= 0) GL.Uniform1(uAlpha, 1.0f);
            if (uCustomCol >= 0) GL.Uniform3(uCustomCol, 0.0f, 0.0f, 0.0f);

            bool isWireframe = chkWireframe != null && chkWireframe.Checked;
            if (uWire >= 0)
            {
                GL.Uniform1(uWire, isWireframe ? 1 : 0);
            }
            if (uHeat >= 0)
            {
                GL.Uniform1(uHeat, (chkHeatmap != null && chkHeatmap.Checked) ? 1 : 0);
            }

            if (isWireframe)
            {
                GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Line);
                GL.Disable(EnableCap.CullFace);
                GL.LineWidth(1.2f);
            }

            GL.BindVertexArray(_meshVao);
            GL.DrawArrays(OpenTK.Graphics.OpenGL.PrimitiveType.Triangles, 0, _meshVertexCount);
            GL.BindVertexArray(0);

            if (isWireframe)
            {
                GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Fill);
                GL.Enable(EnableCap.CullFace);
                GL.LineWidth(1.0f);
            }
        }

        // Seuil max (au carré) d'un segment d'os affiché : 0.8 pour les squelettes à l'échelle UO,
        // relatif à la taille du squelette pour les créatures en grandes unités (Dryad, Changeling...).
        private static float ComputeMaxBoneSegmentSq(IEnumerable<Vector3> positions)
        {
            Vector3 mn = new Vector3(float.MaxValue), mx = new Vector3(float.MinValue);
            bool any = false;
            foreach (var p in positions)
            {
                if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsNaN(p.Z)) continue;
                mn = Vector3.ComponentMin(mn, p);
                mx = Vector3.ComponentMax(mx, p);
                any = true;
            }
            if (!any) return 0.64f;
            Vector3 d = mx - mn;
            float extent = Math.Max(d.X, Math.Max(d.Y, d.Z));
            if (extent <= 2.5f) return 0.64f;
            float lim = extent * 0.6f;
            return lim * lim;
        }

        private void DrawSkeletonLines(Matrix4 mvp)
        {
            var lines = new List<float>();

            // If animation or pose is active, draw dynamic animated bones!
            if (_isAnimTesting && _boneWorldMatrices != null && _previewModel != null)
            {
                int nb = _previewModel.Bones.Count;
                float maxSegSq = ComputeMaxBoneSegmentSq(_boneWorldMatrices.Select(m => m.Row3.Xyz));
                for (int i = 0; i < nb; i++)
                {
                    int pIdx = GetParentIndex(_previewModel.Bones, i);
                    if (pIdx >= 0 && pIdx < _boneWorldMatrices.Length && i < _boneWorldMatrices.Length)
                    {
                        string pName = _previewModel.Bones[pIdx].Name;
                        string cName = _previewModel.Bones[i].Name;
                        if (pName.Equals("__Root", StringComparison.OrdinalIgnoreCase) ||
                            pName.Equals("master_h_male", StringComparison.OrdinalIgnoreCase) ||
                            pName.Equals("Object03", StringComparison.OrdinalIgnoreCase) ||
                            cName.Equals("Object03", StringComparison.OrdinalIgnoreCase) ||
                            pName.StartsWith("camera", StringComparison.OrdinalIgnoreCase) || cName.StartsWith("camera", StringComparison.OrdinalIgnoreCase) ||
                            pName.StartsWith("Spot", StringComparison.OrdinalIgnoreCase) || cName.StartsWith("Spot", StringComparison.OrdinalIgnoreCase) ||
                            pName.StartsWith("Omni", StringComparison.OrdinalIgnoreCase) || cName.StartsWith("Omni", StringComparison.OrdinalIgnoreCase) ||
                            pName.StartsWith("Dummyca", StringComparison.OrdinalIgnoreCase) || cName.StartsWith("Dummyca", StringComparison.OrdinalIgnoreCase))
                            continue;

                        var p0 = _boneWorldMatrices[pIdx].Row3.Xyz;
                        var p1 = _boneWorldMatrices[i].Row3.Xyz;
                        float dSq = (p1 - p0).LengthSquared;
                        if (dSq > 1e-6f && dSq < maxSegSq)
                        {
                            lines.Add(p0.X); lines.Add(p0.Y); lines.Add(p0.Z);
                            lines.Add(p1.X); lines.Add(p1.Y); lines.Add(p1.Z);
                        }
                    }
                }
            }
            else
            {
                // Draw rest pose skeleton connecting bones
                if (_previewModel != null && _previewModel.Bones.Count > 0)
                {
                    int nb = _previewModel.Bones.Count;
                    float maxSegSq = ComputeMaxBoneSegmentSq(_previewModel.Bones.Select(bn => Math.Abs(bn.InverseBindMatrix.Determinant) > 1e-12f ? Matrix4.Invert(bn.InverseBindMatrix).Row3.Xyz : Vector3.Zero));
                    for (int i = 0; i < nb; i++)
                    {
                        int pIdx = GetParentIndex(_previewModel.Bones, i);
                        if (pIdx >= 0 && pIdx < nb)
                        {
                            string pName = _previewModel.Bones[pIdx].Name;
                            string cName = _previewModel.Bones[i].Name;
                            if (pName.Equals("__Root", StringComparison.OrdinalIgnoreCase) ||
                                pName.Equals("master_h_male", StringComparison.OrdinalIgnoreCase) ||
                                pName.Equals("Object03", StringComparison.OrdinalIgnoreCase) ||
                                cName.Equals("Object03", StringComparison.OrdinalIgnoreCase) ||
                                pName.StartsWith("camera", StringComparison.OrdinalIgnoreCase) || cName.StartsWith("camera", StringComparison.OrdinalIgnoreCase) ||
                                pName.StartsWith("Spot", StringComparison.OrdinalIgnoreCase) || cName.StartsWith("Spot", StringComparison.OrdinalIgnoreCase) ||
                                pName.StartsWith("Omni", StringComparison.OrdinalIgnoreCase) || cName.StartsWith("Omni", StringComparison.OrdinalIgnoreCase) ||
                                pName.StartsWith("Dummyca", StringComparison.OrdinalIgnoreCase) || cName.StartsWith("Dummyca", StringComparison.OrdinalIgnoreCase))
                                continue;

                            var w0 = Matrix4.Invert(_previewModel.Bones[pIdx].InverseBindMatrix).Row3.Xyz;
                            var w1 = Matrix4.Invert(_previewModel.Bones[i].InverseBindMatrix).Row3.Xyz;
                            float dSq = (w1 - w0).LengthSquared;
                            if (dSq > 1e-6f && dSq < maxSegSq)
                            {
                                lines.Add(w0.X); lines.Add(w0.Y); lines.Add(w0.Z);
                                lines.Add(w1.X); lines.Add(w1.Y); lines.Add(w1.Z);
                            }
                        }
                    }
                }
                else
                {
                    // Draw rest pose marker bones
                    foreach (var m in _markers)
                    {
                        if (string.IsNullOrEmpty(m.ParentName)) continue;
                        var parent = _markers.FirstOrDefault(x => string.Equals(x.BoneName, m.ParentName, StringComparison.OrdinalIgnoreCase));
                        if (parent != null)
                        {
                            lines.Add(parent.Position.X); lines.Add(parent.Position.Y); lines.Add(parent.Position.Z);
                            lines.Add(m.Position.X); lines.Add(m.Position.Y); lines.Add(m.Position.Z);
                        }
                    }
                }
            }

            if (lines.Count > 0)
            {
                GL.Disable(EnableCap.DepthTest);
                DrawLinesImmediate(mvp, lines.ToArray(), new Vector4(0.2f, 1.0f, 0.4f, 0.95f), 1.5f);
                GL.Enable(EnableCap.DepthTest);
            }
        }

        private void DrawJointMarkers(Matrix4 mvp)
        {
            GL.Disable(EnableCap.DepthTest);
            GL.UseProgram(_shaderLineProg);
            int uMvp = GL.GetUniformLocation(_shaderLineProg, "uMvp");
            int uColor = GL.GetUniformLocation(_shaderLineProg, "uColor");
            GL.UniformMatrix4(uMvp, false, ref mvp);

            // Draw ghost target reference joints in Adaptation Mode
            if (_isClothingAdaptMode && _showGhostTargetBody && _targetReferenceJointPositions.Count > 0)
            {
                foreach (var kvp in _targetReferenceJointPositions)
                {
                    Vector3 tPos = kvp.Value;
                    bool isSnapped = _markers.Any(m => string.Equals(m.BoneName, kvp.Key, StringComparison.OrdinalIgnoreCase) &&
                                                       (m.Position - tPos).LengthSquared < 0.0004f);

                    if (isSnapped)
                    {
                        Vector4 snapCol = new Vector4(0.2f, 1.0f, 0.4f, 0.95f);
                        GL.Uniform4(uColor, snapCol);
                        DrawCrossMarker(mvp, tPos, 0.045f, snapCol);
                        DrawMarkerSelectionBox(mvp, tPos, 0.022f, snapCol);
                    }
                    else
                    {
                        Vector4 targetCol = new Vector4(0.2f, 0.75f, 1.0f, 0.45f);
                        GL.Uniform4(uColor, targetCol);
                        DrawCrossMarker(mvp, tPos, 0.035f, targetCol);
                    }
                }
            }

            for (int i = 0; i < _markers.Count; i++)
            {
                var m = _markers[i];
                bool isPrimary = (i == _selectedMarkerIndex);
                bool isMultiSelected = _selectedMarkerIndices.Contains(i);

                Vector3 pos = GetMarkerVisualPosition(i);

                if (isPrimary)
                {
                    Vector4 col = new Vector4(1f, 0.95f, 0.1f, 1f);
                    GL.Uniform4(uColor, col);
                    DrawCrossMarker(mvp, pos, 0.075f, col);
                    DrawMarkerSelectionBox(mvp, pos, 0.04f, col);
                }
                else if (isMultiSelected)
                {
                    Vector4 col = new Vector4(0.2f, 0.95f, 1.0f, 1f);
                    GL.Uniform4(uColor, col);
                    DrawCrossMarker(mvp, pos, 0.065f, col);
                    DrawMarkerSelectionBox(mvp, pos, 0.035f, col);
                }
                else if (m.IsSnapped)
                {
                    Vector4 col = new Vector4(0.2f, 1.0f, 0.35f, 1.0f);
                    GL.Uniform4(uColor, col);
                    DrawCrossMarker(mvp, pos, 0.055f, col);
                    DrawMarkerSelectionBox(mvp, pos, 0.025f, col);
                }
                else
                {
                    Vector4 col = new Vector4(m.Color.R / 255f, m.Color.G / 255f, m.Color.B / 255f, 1.0f);
                    GL.Uniform4(uColor, col);
                    DrawCrossMarker(mvp, pos, 0.045f, col);
                }
            }

            GL.Enable(EnableCap.DepthTest);
        }

        private void DrawMarkerSelectionBox(Matrix4 mvp, Vector3 c, float s, Vector4 color)
        {
            float[] boxVerts = new float[]
            {
                // Bottom quad
                c.X - s, c.Y - s, c.Z - s,   c.X + s, c.Y - s, c.Z - s,
                c.X + s, c.Y - s, c.Z - s,   c.X + s, c.Y + s, c.Z - s,
                c.X + s, c.Y + s, c.Z - s,   c.X - s, c.Y + s, c.Z - s,
                c.X - s, c.Y + s, c.Z - s,   c.X - s, c.Y - s, c.Z - s,
                // Top quad
                c.X - s, c.Y - s, c.Z + s,   c.X + s, c.Y - s, c.Z + s,
                c.X + s, c.Y - s, c.Z + s,   c.X + s, c.Y + s, c.Z + s,
                c.X + s, c.Y + s, c.Z + s,   c.X - s, c.Y + s, c.Z + s,
                c.X - s, c.Y + s, c.Z + s,   c.X - s, c.Y - s, c.Z + s,
                // Vertical pillars
                c.X - s, c.Y - s, c.Z - s,   c.X - s, c.Y - s, c.Z + s,
                c.X + s, c.Y - s, c.Z - s,   c.X + s, c.Y - s, c.Z + s,
                c.X + s, c.Y + s, c.Z - s,   c.X + s, c.Y + s, c.Z + s,
                c.X - s, c.Y + s, c.Z - s,   c.X - s, c.Y + s, c.Z + s,
            };
            DrawLinesImmediate(mvp, boxVerts, color, 1.5f);
        }

        private void DrawScreenSelectionBox()
        {
            int x1 = Math.Min(_boxSelectStart.X, _boxSelectCurrent.X);
            int x2 = Math.Max(_boxSelectStart.X, _boxSelectCurrent.X);
            int y1 = Math.Min(_boxSelectStart.Y, _boxSelectCurrent.Y);
            int y2 = Math.Max(_boxSelectStart.Y, _boxSelectCurrent.Y);

            if (x2 - x1 < 2 && y2 - y1 < 2) return;

            int w = Math.Max(1, glControl.Width);
            int h = Math.Max(1, glControl.Height);
            Matrix4 ortho = Matrix4.CreateOrthographicOffCenter(0, w, h, 0, -1.0f, 1.0f);

            GL.Disable(EnableCap.DepthTest);
            GL.Disable(EnableCap.CullFace);
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

            // Semi-transparent filled quad
            float[] quadVerts = new float[]
            {
                x1, y1, 0f,
                x2, y1, 0f,
                x2, y2, 0f,

                x1, y1, 0f,
                x2, y2, 0f,
                x1, y2, 0f
            };
            DrawTrianglesImmediate(ortho, quadVerts, new Vector4(0.2f, 0.65f, 1.0f, 0.22f));

            // Solid border lines
            float[] borderVerts = new float[]
            {
                x1, y1, 0f,  x2, y1, 0f,
                x2, y1, 0f,  x2, y2, 0f,
                x2, y2, 0f,  x1, y2, 0f,
                x1, y2, 0f,  x1, y1, 0f
            };
            DrawLinesImmediate(ortho, borderVerts, new Vector4(0.35f, 0.85f, 1.0f, 0.95f), 1.5f);

            GL.Disable(EnableCap.Blend);
            GL.Enable(EnableCap.DepthTest);
            GL.Enable(EnableCap.CullFace);
        }

        private void DrawTrianglesImmediate(Matrix4 mvp, float[] vertices, Vector4 color)
        {
            GL.UseProgram(_shaderLineProg);
            int uMvp = GL.GetUniformLocation(_shaderLineProg, "uMvp");
            int uColor = GL.GetUniformLocation(_shaderLineProg, "uColor");
            GL.UniformMatrix4(uMvp, false, ref mvp);
            GL.Uniform4(uColor, color);

            if (_boneVao == 0) _boneVao = GL.GenVertexArray();
            if (_boneVbo == 0) _boneVbo = GL.GenBuffer();

            GL.BindVertexArray(_boneVao);
            GL.BindBuffer(BufferTarget.ArrayBuffer, _boneVbo);
            GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * sizeof(float), vertices, BufferUsageHint.DynamicDraw);

            GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), 0);
            GL.EnableVertexAttribArray(0);

            GL.DrawArrays(OpenTK.Graphics.OpenGL.PrimitiveType.Triangles, 0, vertices.Length / 3);

            GL.BindVertexArray(0);
            GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
        }

        private void UpdateMarkersInSelectionBox(bool replaceSelection)
        {
            if (glControl.Width <= 0 || glControl.Height <= 0) return;

            int minX = Math.Min(_boxSelectStart.X, _boxSelectCurrent.X);
            int maxX = Math.Max(_boxSelectStart.X, _boxSelectCurrent.X);
            int minY = Math.Min(_boxSelectStart.Y, _boxSelectCurrent.Y);
            int maxY = Math.Max(_boxSelectStart.Y, _boxSelectCurrent.Y);

            float aspect = (float)glControl.Width / Math.Max(1, glControl.Height);
            Matrix4 proj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(45f), aspect, CamNear, CamFar);

            float radYaw = MathHelper.DegreesToRadians(_cameraYaw);
            float radPitch = MathHelper.DegreesToRadians(_cameraPitch);

            Vector3 eyeOffset = new Vector3(
                _cameraDist * MathF.Sin(radYaw) * MathF.Cos(radPitch),
                -_cameraDist * MathF.Cos(radYaw) * MathF.Cos(radPitch),
                _cameraDist * MathF.Sin(radPitch)
            );
            Vector3 eye = _cameraTarget + _cameraPan + eyeOffset;
            Matrix4 view = Matrix4.LookAt(eye, _cameraTarget + _cameraPan, Vector3.UnitZ);
            Matrix4 mvp = view * proj;

            if (replaceSelection)
            {
                _selectedMarkerIndices.Clear();
            }

            for (int i = 0; i < _markers.Count; i++)
            {
                var p = _markers[i].Position;
                Vector4 clip = new Vector4(p, 1.0f) * mvp;
                if (clip.W <= 0.01f) continue;

                Vector3 ndc = clip.Xyz / clip.W;
                float sx = (ndc.X + 1.0f) * 0.5f * glControl.Width;
                float sy = (1.0f - ndc.Y) * 0.5f * glControl.Height;

                if (sx >= minX && sx <= maxX && sy >= minY && sy <= maxY)
                {
                    _selectedMarkerIndices.Add(i);
                }
            }

            if (_selectedMarkerIndices.Count > 0)
            {
                if (!_selectedMarkerIndices.Contains(_selectedMarkerIndex))
                {
                    _selectedMarkerIndex = _selectedMarkerIndices.First();
                }
            }
            else if (replaceSelection)
            {
                _selectedMarkerIndex = -1;
            }
        }

        private void DrawCrossMarker(Matrix4 mvp, Vector3 center, float size, Vector4 color)
        {
            size *= Math.Max(0.02f, _cameraDist / 2.8f);
            float[] crossVerts = new float[]
            {
                center.X - size, center.Y, center.Z,
                center.X + size, center.Y, center.Z,
                center.X, center.Y - size, center.Z,
                center.X, center.Y + size, center.Z,
                center.X, center.Y, center.Z - size,
                center.X, center.Y, center.Z + size
            };

            DrawLinesImmediate(mvp, crossVerts, color, 2.5f);
        }

        private void DrawLinesImmediate(Matrix4 mvp, float[] vertices, Vector4 color, float lineWidth)
        {
            GL.UseProgram(_shaderLineProg);
            int uMvp = GL.GetUniformLocation(_shaderLineProg, "uMvp");
            int uColor = GL.GetUniformLocation(_shaderLineProg, "uColor");
            GL.UniformMatrix4(uMvp, false, ref mvp);
            GL.Uniform4(uColor, color);

            GL.LineWidth(lineWidth);

            if (_boneVao == 0) _boneVao = GL.GenVertexArray();
            if (_boneVbo == 0) _boneVbo = GL.GenBuffer();

            GL.BindVertexArray(_boneVao);
            GL.BindBuffer(BufferTarget.ArrayBuffer, _boneVbo);
            GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * sizeof(float), vertices, BufferUsageHint.DynamicDraw);

            GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), 0);
            GL.EnableVertexAttribArray(0);

            GL.DrawArrays(OpenTK.Graphics.OpenGL.PrimitiveType.Lines, 0, vertices.Length / 3);

            GL.BindVertexArray(0);
            GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
            GL.LineWidth(1.0f);
        }

        private void DrawGrid(Matrix4 mvp)
        {
            const int extent = 5;
            const float step = 0.5f;
            var gridVerts = new List<float>();

            for (int i = -extent; i <= extent; i++)
            {
                float p = i * step;
                gridVerts.Add(p); gridVerts.Add(-extent * step); gridVerts.Add(0);
                gridVerts.Add(p); gridVerts.Add(extent * step); gridVerts.Add(0);

                gridVerts.Add(-extent * step); gridVerts.Add(p); gridVerts.Add(0);
                gridVerts.Add(extent * step); gridVerts.Add(p); gridVerts.Add(0);
            }

            DrawLinesImmediate(mvp, gridVerts.ToArray(), new Vector4(0.25f, 0.25f, 0.28f, 1.0f), 1.0f);

            float[] axes = new float[]
            {
                0, 0, 0,  1, 0, 0, // X: Red
                0, 0, 0,  0, 1, 0, // Y: Green
                0, 0, 0,  0, 0, 1  // Z: Blue
            };
            DrawLinesImmediate(mvp, axes, new Vector4(0.8f, 0.3f, 0.3f, 1.0f), 2.0f);
        }

        // ==========================================
        // MOUSE & CAMERA CONTROLS
        // ==========================================
        private void GlControl_MouseDown(object? sender, MouseEventArgs e)
        {
            _lastMousePos = e.Location;
            bool isCtrl = ModifierKeys.HasFlag(Keys.Control);

            if (e.Button == MouseButtons.Left)
            {
                if (chkWeightBrush != null && chkWeightBrush.Checked)
                {
                    bool isAlt = ModifierKeys.HasFlag(Keys.Alt) || _isPipetteActive;
                    if (isAlt)
                    {
                        if (PickBoneFromVertexUnderCursor(e.X, e.Y))
                        {
                            if (_isPipetteActive)
                            {
                                _isPipetteActive = false;
                                if (btnBrushPipette != null)
                                {
                                    btnBrushPipette.BackColor = Color.FromArgb(35, 35, 45);
                                    btnBrushPipette.ForeColor = Color.Cyan;
                                }
                            }
                        }
                        return;
                    }

                    int pickedMarker = PickMarkerAtScreen(e.X, e.Y);
                    if (pickedMarker >= 0)
                    {
                        _selectedMarkerIndex = pickedMarker;
                        _selectedMarkerIndices.Clear();
                        _selectedMarkerIndices.Add(pickedMarker);
                        if (pickedMarker < cbJoints.Items.Count) cbJoints.SelectedIndex = pickedMarker;
                        UpdateNudValues();
                        UpdateBrushActiveBoneLabel();
                        if (chkHeatmap != null && chkHeatmap.Checked) UpdateHeatmapColors();
                        glControl.Invalidate();
                        return;
                    }

                    _isPaintingWeights = true;
                    PushUndoState("Pinceau de poids");
                    ApplyWeightBrushAtScreen(e.X, e.Y);
                    return;
                }

                int picked = PickMarkerAtScreen(e.X, e.Y);

                if (isCtrl)
                {
                    if (picked >= 0)
                    {
                        // Ctrl + Click on a marker: toggle in selection
                        if (_selectedMarkerIndices.Contains(picked))
                        {
                            _selectedMarkerIndices.Remove(picked);
                            if (_selectedMarkerIndex == picked)
                            {
                                _selectedMarkerIndex = _selectedMarkerIndices.Count > 0 ? _selectedMarkerIndices.First() : -1;
                            }
                        }
                        else
                        {
                            _selectedMarkerIndices.Add(picked);
                            _selectedMarkerIndex = picked;
                        }

                        if (_selectedMarkerIndex >= 0 && _selectedMarkerIndex < _markers.Count)
                        {
                            cbJoints.SelectedIndex = _selectedMarkerIndex;
                            UpdateNudValues();
                        }

                        SetupMarkerDrag(e.X, e.Y);
                        glControl.Invalidate();
                        return;
                    }
                    else
                    {
                        // Ctrl + Click in empty space: start marquee selection box!
                        _isBoxSelecting = true;
                        _boxSelectStart = e.Location;
                        _boxSelectCurrent = e.Location;
                        if (!ModifierKeys.HasFlag(Keys.Shift))
                        {
                            _selectedMarkerIndices.Clear();
                            _selectedMarkerIndex = -1;
                        }
                        glControl.Invalidate();
                        return;
                    }
                }
                else
                {
                    if (picked >= 0)
                    {
                        // Click on a marker without Ctrl:
                        if (!_selectedMarkerIndices.Contains(picked))
                        {
                            _selectedMarkerIndices.Clear();
                            _selectedMarkerIndices.Add(picked);
                            _selectedMarkerIndex = picked;
                        }
                        else
                        {
                            _selectedMarkerIndex = picked;
                        }

                        cbJoints.SelectedIndex = _selectedMarkerIndex;
                        UpdateNudValues();

                        SetupMarkerDrag(e.X, e.Y);
                        glControl.Invalidate();
                        return;
                    }
                    else
                    {
                        // Click in empty space without Ctrl: clear selection
                        _selectedMarkerIndices.Clear();
                        _selectedMarkerIndex = -1;
                        glControl.Invalidate();

                        if (_currentViewMode == RigViewMode.Free3D)
                        {
                            _isOrbiting = true;
                        }
                        else
                        {
                            _isPanning = true;
                            glControl.Cursor = Cursors.Hand;
                        }
                        return;
                    }
                }
            }
            else if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle)
            {
                _isPanning = true;
                glControl.Cursor = Cursors.Hand;
            }
        }

        private Vector3 GetMarkerVisualPosition(int markerIndex)
        {
            if (markerIndex < 0 || markerIndex >= _markers.Count) return Vector3.Zero;
            var m = _markers[markerIndex];
            if (_isAnimTesting && _boneWorldMatrices != null && _previewModel != null)
            {
                int bidx = _previewModel.Bones.FindIndex(b => string.Equals(b.Name, m.BoneName, StringComparison.OrdinalIgnoreCase));
                if (bidx >= 0 && bidx < _boneWorldMatrices.Length)
                {
                    return _boneWorldMatrices[bidx].Row3.Xyz;
                }
            }
            return m.Position;
        }

        private void RefreshAnimatedPoseIfTesting()
        {
            if (_isAnimTesting && (_testAnim != null || _fingerFlexAmount > 0.001f))
            {
                ApplyAnimationPose(_animTime);
            }
        }

        private void SetupMarkerDrag(int mouseX, int mouseY)
        {
            if (_selectedMarkerIndex < 0 || _selectedMarkerIndex >= _markers.Count) return;

            CommitPendingNudUndo();
            _dragUndoState = CaptureCurrentState("Déplacement repère(s)");

            _isDraggingMarker = true;
            _dragStartMarkerPositions.Clear();
            foreach (int idx in _selectedMarkerIndices)
            {
                if (idx >= 0 && idx < _markers.Count)
                {
                    _dragStartMarkerPositions[idx] = _markers[idx].Position;
                }
            }

            var m = _markers[_selectedMarkerIndex];
            Vector3 visualPos = GetMarkerVisualPosition(_selectedMarkerIndex);
            _dragStartMarkerPos = visualPos;
            _dragPlanePoint = visualPos;

            if (_currentViewMode == RigViewMode.Front || _currentViewMode == RigViewMode.Back ||
                ((Math.Abs(_cameraYaw) < 15f || Math.Abs(_cameraYaw - 180f) < 15f) && Math.Abs(_cameraPitch) < 15f))
            {
                // Plane normal is strictly Y (plane is X/Z)
                _dragPlaneNormal = new Vector3(0f, (_cameraYaw > 90f && _cameraYaw < 270f) ? 1f : -1f, 0f);
            }
            else if (_currentViewMode == RigViewMode.Profile ||
                ((Math.Abs(_cameraYaw - 90f) < 15f || Math.Abs(_cameraYaw + 90f) < 15f || Math.Abs(_cameraYaw - 270f) < 15f) && Math.Abs(_cameraPitch) < 15f))
            {
                // Plane normal is strictly X (plane is Y/Z)
                _dragPlaneNormal = new Vector3((_cameraYaw > 0f && _cameraYaw < 180f) ? 1f : -1f, 0f, 0f);
            }
            else
            {
                float radYaw = MathHelper.DegreesToRadians(_cameraYaw);
                float radPitch = MathHelper.DegreesToRadians(_cameraPitch);
                _dragPlaneNormal = new Vector3(
                    MathF.Sin(radYaw) * MathF.Cos(radPitch),
                    -MathF.Cos(radYaw) * MathF.Cos(radPitch),
                    MathF.Sin(radPitch)
                ).Normalized();
            }

            if (UnprojectMouseToPlane(mouseX, mouseY, _dragPlanePoint, _dragPlaneNormal, out Vector3 initialHit))
            {
                _dragGrabOffset = _dragStartMarkerPos - initialHit;
            }
            else
            {
                _dragGrabOffset = Vector3.Zero;
            }
        }

        private void GlControl_MouseMove(object? sender, MouseEventArgs e)
        {
            int dx = e.X - _lastMousePos.X;
            int dy = e.Y - _lastMousePos.Y;
            _lastMousePos = e.Location;

            if (chkWeightBrush != null && chkWeightBrush.Checked)
            {
                _hasBrush3DHit = RaycastMeshSurface(e.X, e.Y, out _brush3DPos);
                if (_isPaintingWeights && _hasBrush3DHit)
                {
                    ApplyWeightBrushAt3DPos(_brush3DPos);
                }
                glControl.Invalidate();
                if (_isPaintingWeights) return;
            }

            if (_isBoxSelecting)
            {
                _boxSelectCurrent = e.Location;
                UpdateMarkersInSelectionBox(replaceSelection: !ModifierKeys.HasFlag(Keys.Shift));
                glControl.Invalidate();
                return;
            }

            // 1:1 Ray-Plane unprojection dragging with multi-marker group movement
            if (_isDraggingMarker && _selectedMarkerIndex >= 0 && _selectedMarkerIndex < _markers.Count)
            {
                if (UnprojectMouseToPlane(e.X, e.Y, _dragPlanePoint, _dragPlaneNormal, out Vector3 rawHit))
                {
                    Vector3 targetHit = rawHit + _dragGrabOffset;
                    Vector3 primaryNewPos;

                    if (_currentViewMode == RigViewMode.Front || _currentViewMode == RigViewMode.Back ||
                        ((Math.Abs(_cameraYaw) < 15f || Math.Abs(_cameraYaw - 180f) < 15f) && Math.Abs(_cameraPitch) < 15f))
                    {
                        // Front or Back view: STRICTLY X and Z move! Y is 100% locked to initial marker depth!
                        primaryNewPos = new Vector3(targetHit.X, _dragStartMarkerPos.Y, targetHit.Z);
                    }
                    else if (_currentViewMode == RigViewMode.Profile ||
                        ((Math.Abs(_cameraYaw - 90f) < 15f || Math.Abs(_cameraYaw + 90f) < 15f || Math.Abs(_cameraYaw - 270f) < 15f) && Math.Abs(_cameraPitch) < 15f))
                    {
                        // Profile view: STRICTLY Y and Z move! X is 100% locked to initial marker lateral!
                        primaryNewPos = new Vector3(_dragStartMarkerPos.X, targetHit.Y, targetHit.Z);
                    }
                    else
                    {
                        // Free 3D view: follows camera plane
                        primaryNewPos = targetHit;
                    }

                    // In Mode 2 (Adaptation), check magnetic snapping on target joint
                    if (_isClothingAdaptMode && chkMagnetSnap != null && chkMagnetSnap.Checked && _selectedMarkerIndex >= 0)
                    {
                        var curM = _markers[_selectedMarkerIndex];
                        if (_targetReferenceJointPositions.TryGetValue(curM.BoneName, out Vector3 targetPos))
                        {
                            if ((primaryNewPos - targetPos).Length <= _snapDistance)
                            {
                                primaryNewPos = targetPos;
                                curM.IsSnapped = true;
                            }
                            else
                            {
                                curM.IsSnapped = false;
                            }
                        }
                        else
                        {
                            float minDistSq = _snapDistance * _snapDistance;
                            Vector3 bestTargetPos = Vector3.Zero;
                            bool foundBest = false;
                            foreach (var kvp in _targetReferenceJointPositions)
                            {
                                float dSq = (primaryNewPos - kvp.Value).LengthSquared;
                                if (dSq <= minDistSq)
                                {
                                    minDistSq = dSq;
                                    bestTargetPos = kvp.Value;
                                    foundBest = true;
                                }
                            }
                            if (foundBest)
                            {
                                primaryNewPos = bestTargetPos;
                                curM.IsSnapped = true;
                            }
                            else
                            {
                                curM.IsSnapped = false;
                            }
                        }
                    }

                    Vector3 delta = primaryNewPos - _dragStartMarkerPos;

                    // Apply delta to all selected markers
                    foreach (var kvp in _dragStartMarkerPositions)
                    {
                        int idx = kvp.Key;
                        if (idx >= 0 && idx < _markers.Count)
                        {
                            var curM = _markers[idx];
                            curM.Position = kvp.Value + delta;

                            // Automatic X symmetry for non-selected symmetric counterpart
                            if (chkSymmetry.Checked && !string.IsNullOrEmpty(curM.SymmetricBoneName))
                            {
                                int symIdx = _markers.FindIndex(x => string.Equals(x.BoneName, curM.SymmetricBoneName, StringComparison.OrdinalIgnoreCase));
                                if (symIdx >= 0 && !_selectedMarkerIndices.Contains(symIdx))
                                {
                                    var symM = _markers[symIdx];
                                    Vector3 symPos = new Vector3(-curM.Position.X, curM.Position.Y, curM.Position.Z);
                                    if (_isClothingAdaptMode && chkMagnetSnap != null && chkMagnetSnap.Checked &&
                                        _targetReferenceJointPositions.TryGetValue(symM.BoneName, out Vector3 symTargetPos))
                                    {
                                        if ((symPos - symTargetPos).Length <= _snapDistance)
                                        {
                                            symPos = symTargetPos;
                                            symM.IsSnapped = true;
                                        }
                                        else
                                        {
                                            symM.IsSnapped = false;
                                        }
                                    }
                                    symM.Position = symPos;
                                }
                            }
                        }
                    }

                    UpdateNudValues();
                    EnsurePreviewModel();
                    if (_liveDeformMeshWithBones && _currentTransformTarget != RigTransformTarget.Skeleton)
                    {
                        UpdateClothingAdaptationDeformation();
                    }
                    RefreshAnimatedPoseIfTesting();
                    glControl.Invalidate();
                }
                return;
            }

            if (_isOrbiting)
            {
                _cameraYaw += dx * 0.4f;
                _cameraPitch = MathHelper.Clamp(_cameraPitch - dy * 0.4f, -85f, 85f);
                glControl.Invalidate();
            }
            else if (_isPanning)
            {
                float radYaw = MathHelper.DegreesToRadians(_cameraYaw);
                Vector3 right = new Vector3(MathF.Cos(radYaw), -MathF.Sin(radYaw), 0f);
                Vector3 up = Vector3.UnitZ;

                float panScale = 0.0025f * (_cameraDist / 2.5f);
                _cameraPan -= (right * dx * panScale) - (up * dy * panScale);
                glControl.Invalidate();
            }
        }

        private void GlControl_MouseUp(object? sender, MouseEventArgs e)
        {
            if (_isPaintingWeights)
            {
                _isPaintingWeights = false;
                glControl.Invalidate();
            }

            if (_isBoxSelecting)
            {
                _isBoxSelecting = false;
                _boxSelectCurrent = e.Location;
                UpdateMarkersInSelectionBox(replaceSelection: !ModifierKeys.HasFlag(Keys.Shift));
                if (_selectedMarkerIndices.Count > 0)
                {
                    if (!_selectedMarkerIndices.Contains(_selectedMarkerIndex))
                        _selectedMarkerIndex = _selectedMarkerIndices.First();

                    cbJoints.SelectedIndex = _selectedMarkerIndex;
                    UpdateNudValues();
                }
                glControl.Invalidate();
            }

            if (_isDraggingMarker && _dragUndoState != null)
            {
                bool moved = false;
                foreach (var kvp in _dragStartMarkerPositions)
                {
                    if (kvp.Key >= 0 && kvp.Key < _markers.Count)
                    {
                        if ((_markers[kvp.Key].Position - kvp.Value).LengthSquared > 0.000001f)
                        {
                            moved = true;
                            break;
                        }
                    }
                }
                if (moved)
                {
                    _undoList.Add(_dragUndoState);
                    if (_undoList.Count > MaxUndoSteps) _undoList.RemoveAt(0);
                    _redoList.Clear();
                    UpdateUndoRedoButtons();
                }
                _dragUndoState = null;
            }

            _isDraggingMarker = false;
            _dragStartMarkerPositions.Clear();
            _isOrbiting = false;
            _isPanning = false;
            glControl.Cursor = Cursors.Default;
        }

        private void GlControl_MouseWheel(object? sender, MouseEventArgs e)
        {
            if ((Control.ModifierKeys & Keys.Control) == Keys.Control && nudBrushRadius != null && chkWeightBrush != null && chkWeightBrush.Checked)
            {
                decimal cur = nudBrushRadius.Value;
                decimal step = cur <= 0.05m ? 0.002m : (cur <= 0.2m ? 0.01m : 0.05m);
                decimal nv = e.Delta > 0 ? cur + step : cur - step;
                nudBrushRadius.Value = Math.Max(nudBrushRadius.Minimum, Math.Min(nudBrushRadius.Maximum, nv));
                glControl.Invalidate();
                return;
            }
            float zoomFactor = e.Delta > 0 ? 0.9f : 1.1f;
            _cameraDist = MathHelper.Clamp(_cameraDist * zoomFactor, 0.3f, _cameraMaxDist);
            glControl.Invalidate();
        }

        private bool UnprojectMouseToPlane(int mouseX, int mouseY, Vector3 planePoint, Vector3 planeNormal, out Vector3 hitPoint)
        {
            hitPoint = Vector3.Zero;
            if (glControl.Width <= 0 || glControl.Height <= 0) return false;

            float aspect = (float)glControl.Width / Math.Max(1, glControl.Height);
            Matrix4 proj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(45f), aspect, CamNear, CamFar);

            float radYaw = MathHelper.DegreesToRadians(_cameraYaw);
            float radPitch = MathHelper.DegreesToRadians(_cameraPitch);

            Vector3 eyeOffset = new Vector3(
                _cameraDist * MathF.Sin(radYaw) * MathF.Cos(radPitch),
                -_cameraDist * MathF.Cos(radYaw) * MathF.Cos(radPitch),
                _cameraDist * MathF.Sin(radPitch)
            );
            Vector3 eye = _cameraTarget + _cameraPan + eyeOffset;
            Matrix4 view = Matrix4.LookAt(eye, _cameraTarget + _cameraPan, Vector3.UnitZ);
            Matrix4 invMvp = Matrix4.Invert(view * proj);

            float ndcX = (2.0f * mouseX) / glControl.Width - 1.0f;
            float ndcY = 1.0f - (2.0f * mouseY) / glControl.Height;

            Vector4 nearPoint4 = new Vector4(ndcX, ndcY, -1.0f, 1.0f) * invMvp;
            Vector4 farPoint4 = new Vector4(ndcX, ndcY, 1.0f, 1.0f) * invMvp;

            if (Math.Abs(nearPoint4.W) < 1e-6f || Math.Abs(farPoint4.W) < 1e-6f) return false;

            Vector3 nearPoint = nearPoint4.Xyz / nearPoint4.W;
            Vector3 farPoint = farPoint4.Xyz / farPoint4.W;
            Vector3 rayDir = (farPoint - nearPoint).Normalized();

            float denom = Vector3.Dot(rayDir, planeNormal);
            if (Math.Abs(denom) < 1e-5f) return false;

            float t = Vector3.Dot(planePoint - nearPoint, planeNormal) / denom;
            hitPoint = nearPoint + rayDir * t;
            return true;
        }

        private int PickMarkerAtScreen(int mouseX, int mouseY)
        {
            if (glControl.Width <= 0 || glControl.Height <= 0) return -1;

            float aspect = (float)glControl.Width / Math.Max(1, glControl.Height);
            Matrix4 proj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(45f), aspect, CamNear, CamFar);

            float radYaw = MathHelper.DegreesToRadians(_cameraYaw);
            float radPitch = MathHelper.DegreesToRadians(_cameraPitch);

            Vector3 eyeOffset = new Vector3(
                _cameraDist * MathF.Sin(radYaw) * MathF.Cos(radPitch),
                -_cameraDist * MathF.Cos(radYaw) * MathF.Cos(radPitch),
                _cameraDist * MathF.Sin(radPitch)
            );
            Vector3 eye = _cameraTarget + _cameraPan + eyeOffset;
            Matrix4 view = Matrix4.LookAt(eye, _cameraTarget + _cameraPan, Vector3.UnitZ);
            Matrix4 mvp = view * proj;

            int bestIdx = -1;
            float maxPickRadiusSq = 28f * 28f; // 28px pick radius
            float bestDistSq = maxPickRadiusSq;
            float bestDepth = float.MaxValue;

            for (int i = 0; i < _markers.Count; i++)
            {
                var p = GetMarkerVisualPosition(i);
                Vector4 clip = new Vector4(p, 1.0f) * mvp;
                if (clip.W <= 0.01f) continue;

                Vector3 ndc = clip.Xyz / clip.W;
                float sx = (ndc.X + 1.0f) * 0.5f * glControl.Width;
                float sy = (1.0f - ndc.Y) * 0.5f * glControl.Height;

                float distSq = (sx - mouseX) * (sx - mouseX) + (sy - mouseY) * (sy - mouseY);
                if (distSq > maxPickRadiusSq) continue;

                float depth = clip.Z / clip.W;

                if (bestIdx < 0)
                {
                    bestIdx = i;
                    bestDistSq = distSq;
                    bestDepth = depth;
                }
                else
                {
                    // If marker i is substantially closer to the cursor in screen space, choose it
                    if (distSq < bestDistSq - 64f) // ~8px closer
                    {
                        bestIdx = i;
                        bestDistSq = distSq;
                        bestDepth = depth;
                    }
                    // If screen distances are comparable, prefer the marker closer in depth (foreground)
                    else if (Math.Abs(distSq - bestDistSq) <= 64f && depth < bestDepth)
                    {
                        bestIdx = i;
                        bestDistSq = distSq;
                        bestDepth = depth;
                    }
                }
            }

            return bestIdx;
        }

        private void SaveRigTemplate()
        {
            try
            {
                string presetsDir = Path.Combine(_basePath, "Presets_Rig");
                if (!Directory.Exists(presetsDir)) Directory.CreateDirectory(presetsDir);

                using var sfd = new SaveFileDialog
                {
                    Title = Localization.Tr("rig_dlg_save_tpl", "Sauvegarder le gabarit de repères de rig"),
                    InitialDirectory = presetsDir,
                    Filter = "Gabarit Rig JSON (*.json)|*.json",
                    FileName = (!string.IsNullOrEmpty(_currentModelPath) ? Path.GetFileNameWithoutExtension(_currentModelPath) : "RigTemplate") + "_rig.json"
                };

                if (sfd.ShowDialog(this) != DialogResult.OK) return;

                var template = new RigTemplateFile
                {
                    TemplateName = Path.GetFileNameWithoutExtension(sfd.FileName),
                    SkeletonType = rbCustom.Checked ? _customSkeletonName : (rbFemale.Checked ? "Female" : "Male"),
                    CreatedAt = DateTime.Now,
                    Markers = _markers.Select(m => new RigMarkerTemplate
                    {
                        BoneName = m.BoneName,
                        PosX = m.Position.X,
                        PosY = m.Position.Y,
                        PosZ = m.Position.Z,
                        Roll = m.RotationDegrees.X,
                        Pitch = m.RotationDegrees.Y,
                        Yaw = m.RotationDegrees.Z
                    }).ToList()
                };

                // Sauvegarder les poids de skinning (retouches heatmap au pinceau)
                if (_rawSkin != null && _rawSkin.Length > 0)
                {
                    template.VertexCount = _rawSkin.Length;
                    template.SkinWeights = new List<List<VertexWeightEntry>>(_rawSkin.Length);
                    for (int v = 0; v < _rawSkin.Length; v++)
                    {
                        var infs = _rawSkin[v];
                        if (infs == null || infs.Length == 0)
                        {
                            template.SkinWeights.Add(new List<VertexWeightEntry>());
                        }
                        else
                        {
                            var list = new List<VertexWeightEntry>(infs.Length);
                            for (int k = 0; k < infs.Length; k++)
                            {
                                string bName = (_previewModel?.Bones != null && infs[k].BoneId >= 0 && infs[k].BoneId < _previewModel.Bones.Count)
                                    ? _previewModel.Bones[infs[k].BoneId].Name
                                    : string.Empty;
                                list.Add(new VertexWeightEntry { BoneId = infs[k].BoneId, BoneName = bName, Weight = infs[k].Weight });
                            }
                            template.SkinWeights.Add(list);
                        }
                    }
                }

                string json = System.Text.Json.JsonSerializer.Serialize(template, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(sfd.FileName, json);
                string skinMsg = (template.SkinWeights != null && template.SkinWeights.Count > 0)
                    ? $"\n• {template.SkinWeights.Count:N0} sommets avec poids de heatmap sauvegardés"
                    : "";
                MessageBox.Show($"Gabarit sauvegardé avec succès :\n• {template.Markers.Count} articulations{skinMsg}\n\nFichier : {Path.GetFileName(sfd.FileName)}", "Gabarit Sauvegardé", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erreur lors de la sauvegarde : " + ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LoadRigTemplate()
        {
            try
            {
                string presetsDir = Path.Combine(_basePath, "Presets_Rig");
                if (!Directory.Exists(presetsDir)) Directory.CreateDirectory(presetsDir);

                using var ofd = new OpenFileDialog
                {
                    Title = Localization.Tr("rig_dlg_load_tpl", "Charger un gabarit de repères de rig"),
                    InitialDirectory = presetsDir,
                    Filter = "Gabarit Rig JSON (*.json)|*.json|Tous les fichiers (*.*)|*.*"
                };

                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                string json = File.ReadAllText(ofd.FileName);
                var template = System.Text.Json.JsonSerializer.Deserialize<RigTemplateFile>(json);
                if (template == null || template.Markers == null || template.Markers.Count == 0)
                {
                    MessageBox.Show("Fichier de gabarit invalide ou vide.", "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                CommitPendingNudUndo();
                PushUndoState("Charger gabarit: " + Path.GetFileNameWithoutExtension(ofd.FileName));
                int matched = 0;
                foreach (var tm in template.Markers)
                {
                    var m = _markers.FirstOrDefault(x => string.Equals(x.BoneName, tm.BoneName, StringComparison.OrdinalIgnoreCase));
                    if (m != null)
                    {
                        m.Position = new Vector3(tm.PosX, tm.PosY, tm.PosZ);
                        m.RotationDegrees = new Vector3(tm.Roll, tm.Pitch, tm.Yaw);
                        matched++;
                    }
                }

                int weightsRestored = 0;
                if (template.SkinWeights != null && template.SkinWeights.Count > 0 && _rawSkin != null && _rawSkin.Length == template.SkinWeights.Count)
                {
                    for (int v = 0; v < _rawSkin.Length; v++)
                    {
                        var entries = template.SkinWeights[v];
                        if (entries != null && entries.Count > 0)
                        {
                            var infs = new List<VertexInfluence>(entries.Count);
                            foreach (var e in entries)
                            {
                                int bId = e.BoneId;
                                if (!string.IsNullOrEmpty(e.BoneName) && _previewModel?.Bones != null)
                                {
                                    int matchedBone = _previewModel.Bones.FindIndex(b => string.Equals(b.Name, e.BoneName, StringComparison.OrdinalIgnoreCase));
                                    if (matchedBone >= 0) bId = matchedBone;
                                }
                                infs.Add(new VertexInfluence { BoneId = bId, Weight = e.Weight });
                            }
                            _rawSkin[v] = infs.ToArray();
                        }
                        else
                        {
                            _rawSkin[v] = Array.Empty<VertexInfluence>();
                        }
                    }

                    int sOff = 0;
                    if (_previewModel?.Parts != null)
                    {
                        foreach (var part in _previewModel.Parts)
                        {
                            int pc = part.Vertices.Length;
                            var pSkin = new VertexInfluence[pc][];
                            for (int pv = 0; pv < pc && sOff + pv < _rawSkin.Length; pv++)
                                pSkin[pv] = _rawSkin[sOff + pv];
                            part.Skin = pSkin;
                            sOff += pc;
                        }
                    }

                    _hasManualSkinWeights = true;
                    if (chkForceAutoSkin != null) chkForceAutoSkin.Checked = false;
                    weightsRestored = template.SkinWeights.Count;
                }

                EnsurePreviewModel();
                UpdateNudValues();
                if (chkHeatmap != null && chkHeatmap.Checked) UpdateHeatmapColors();
                RefreshAnimatedPoseIfTesting();
                glControl.Invalidate();

                string skinReport = weightsRestored > 0
                    ? $"\n• {weightsRestored:N0} sommets avec poids de heatmap restaurés avec succès !"
                    : "";
                MessageBox.Show($"Gabarit chargé avec succès :\n• {matched} / {template.Markers.Count} articulations appliquées.{skinReport}", "Gabarit Appliqué", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erreur lors du chargement : " + ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ApplySymmetry(bool leftToRight)
        {
            CommitPendingNudUndo();
            PushUndoState(leftToRight ? "Miroir G ➔ D" : "Miroir D ➔ G");
            int count = 0;

            foreach (var m in _markers)
            {
                bool isSource = leftToRight 
                    ? (m.BoneName.Contains(" L ", StringComparison.OrdinalIgnoreCase) || m.BoneName.StartsWith("Bip01 L ", StringComparison.OrdinalIgnoreCase) || m.BoneName.EndsWith("_L", StringComparison.OrdinalIgnoreCase))
                    : (m.BoneName.Contains(" R ", StringComparison.OrdinalIgnoreCase) || m.BoneName.StartsWith("Bip01 R ", StringComparison.OrdinalIgnoreCase) || m.BoneName.EndsWith("_R", StringComparison.OrdinalIgnoreCase));

                if (!isSource) continue;

                string targetName = m.SymmetricBoneName;
                if (string.IsNullOrEmpty(targetName))
                {
                    if (leftToRight)
                    {
                        targetName = m.BoneName.Replace(" L ", " R ")
                                               .Replace("Bip01 L ", "Bip01 R ")
                                               .Replace("_L", "_R");
                    }
                    else
                    {
                        targetName = m.BoneName.Replace(" R ", " L ")
                                               .Replace("Bip01 R ", "Bip01 L ")
                                               .Replace("_R", "_L");
                    }
                }

                var targetMarker = _markers.FirstOrDefault(x => string.Equals(x.BoneName, targetName, StringComparison.OrdinalIgnoreCase));
                if (targetMarker != null && !ReferenceEquals(targetMarker, m))
                {
                    targetMarker.Position = new Vector3(-m.Position.X, m.Position.Y, m.Position.Z);
                    targetMarker.RotationDegrees = new Vector3(-m.RotationDegrees.X, -m.RotationDegrees.Y, -m.RotationDegrees.Z);
                    count++;
                }
            }

            EnsurePreviewModel();
            UpdateNudValues();
            if (chkHeatmap != null && chkHeatmap.Checked) UpdateHeatmapColors();
            RefreshAnimatedPoseIfTesting();
            glControl.Invalidate();
            MessageBox.Show($"{count} articulation(s) synchronisée(s) par miroir.", "Miroir Symétrique", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ==========================================
        // WEIGHT BRUSH (PINCEAU DE POIDS 3D)
        // ==========================================
        private void UpdateBrushActiveBoneLabel()
        {
            if (lblBrushBone == null) return;
            int bIdx = GetActiveBrushBoneIndex();
            if (bIdx >= 0 && _previewModel != null && bIdx < _previewModel.Bones.Count)
            {
                string name = _previewModel.Bones[bIdx].Name;
                lblBrushBone.Text = Localization.TrFmt("rig_brush_bone_fmt", "🦴 Os : {0}", name);
                lblBrushBone.ForeColor = Color.PaleGreen;
            }
            else
            {
                lblBrushBone.Text = Localization.Tr("rig_brush_bone_none", "🦴 Os : (Sélectionnez une croix)");
                lblBrushBone.ForeColor = Color.OrangeRed;
            }
        }

        private int GetActiveBrushBoneIndex()
        {
            if (_selectedMarkerIndex >= 0 && _selectedMarkerIndex < _markers.Count && _previewModel != null)
            {
                string bName = _markers[_selectedMarkerIndex].BoneName;
                return _previewModel.Bones.FindIndex(b => string.Equals(b.Name, bName, StringComparison.OrdinalIgnoreCase));
            }
            return -1;
        }

        private int GetSymmetricBoneIndex(int boneIdx)
        {
            if (_previewModel == null || boneIdx < 0 || boneIdx >= _previewModel.Bones.Count) return -1;
            string curName = _previewModel.Bones[boneIdx].Name;
            var m = _markers.FirstOrDefault(x => string.Equals(x.BoneName, curName, StringComparison.OrdinalIgnoreCase));
            if (m != null && !string.IsNullOrEmpty(m.SymmetricBoneName))
            {
                return _previewModel.Bones.FindIndex(b => string.Equals(b.Name, m.SymmetricBoneName, StringComparison.OrdinalIgnoreCase));
            }
            return -1;
        }

        private void BuildSymmetricVertexMap()
        {
            if (_baseVertices == null || _baseVertices.Length == 0)
            {
                _symmetricVertexMap = null;
                return;
            }

            int n = _baseVertices.Length;
            _symmetricVertexMap = new int[n];
            for (int i = 0; i < n; i++) _symmetricVertexMap[i] = -1;

            float tol = 0.005f;
            float tolSq = tol * tol;
            float bucketSize = 0.02f;
            var buckets = new Dictionary<(int, int), List<int>>();

            for (int i = 0; i < n; i++)
            {
                int by = (int)MathF.Floor(_baseVertices[i].Y / bucketSize);
                int bz = (int)MathF.Floor(_baseVertices[i].Z / bucketSize);
                var key = (by, bz);
                if (!buckets.TryGetValue(key, out var list))
                {
                    list = new List<int>();
                    buckets[key] = list;
                }
                list.Add(i);
            }

            for (int i = 0; i < n; i++)
            {
                if (_symmetricVertexMap[i] >= 0) continue;

                var v = _baseVertices[i];
                if (MathF.Abs(v.X) < 0.001f)
                {
                    _symmetricVertexMap[i] = i;
                    continue;
                }

                Vector3 target = new Vector3(-v.X, v.Y, v.Z);
                int by = (int)MathF.Floor(target.Y / bucketSize);
                int bz = (int)MathF.Floor(target.Z / bucketSize);

                int bestJ = -1;
                float bestDistSq = tolSq;

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (buckets.TryGetValue((by + dy, bz + dz), out var list))
                        {
                            foreach (int j in list)
                            {
                                float d2 = (_baseVertices[j] - target).LengthSquared;
                                if (d2 < bestDistSq)
                                {
                                    bestDistSq = d2;
                                    bestJ = j;
                                }
                            }
                        }
                    }
                }

                if (bestJ >= 0)
                {
                    _symmetricVertexMap[i] = bestJ;
                    _symmetricVertexMap[bestJ] = i;
                }
                else
                {
                    _symmetricVertexMap[i] = i;
                }
            }
        }

        private int GetSymmetricVertexIndex(int vIdx)
        {
            if (_symmetricVertexMap == null || _symmetricVertexMap.Length != (_baseVertices?.Length ?? 0))
            {
                BuildSymmetricVertexMap();
            }
            if (_symmetricVertexMap != null && vIdx >= 0 && vIdx < _symmetricVertexMap.Length)
            {
                return _symmetricVertexMap[vIdx];
            }
            return vIdx;
        }

        private bool PickBoneFromVertexUnderCursor(int mouseX, int mouseY)
        {
            if (RaycastMeshSurface(mouseX, mouseY, out Vector3 hitPoint))
            {
                if (_brushClosestVertex >= 0 && _rawSkin != null && _brushClosestVertex < _rawSkin.Length)
                {
                    var infs = _rawSkin[_brushClosestVertex];
                    if (infs != null && infs.Length > 0)
                    {
                        var bestInf = infs.OrderByDescending(x => x.Weight).First();
                        if (bestInf.Weight > 0.001f && bestInf.BoneId >= 0 && _previewModel != null && bestInf.BoneId < _previewModel.Bones.Count)
                        {
                            string boneName = _previewModel.Bones[bestInf.BoneId].Name;
                            int mIdx = _markers.FindIndex(m => string.Equals(m.BoneName, boneName, StringComparison.OrdinalIgnoreCase));
                            if (mIdx >= 0)
                            {
                                _selectedMarkerIndex = mIdx;
                                _selectedMarkerIndices.Clear();
                                _selectedMarkerIndices.Add(mIdx);
                                if (mIdx < cbJoints.Items.Count) cbJoints.SelectedIndex = mIdx;
                                UpdateNudValues();
                                UpdateBrushActiveBoneLabel();
                                if (chkHeatmap != null && chkHeatmap.Checked) UpdateHeatmapColors();
                                glControl.Invalidate();
                                return true;
                            }
                        }
                    }
                }
            }
            return false;
        }

        private bool RaycastMeshSurface(int mouseX, int mouseY, out Vector3 hitPoint)
        {
            hitPoint = Vector3.Zero;
            if (glControl.Width <= 0 || glControl.Height <= 0) return false;

            float aspect = (float)glControl.Width / Math.Max(1, glControl.Height);
            Matrix4 proj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(45f), aspect, CamNear, CamFar);

            float radYaw = MathHelper.DegreesToRadians(_cameraYaw);
            float radPitch = MathHelper.DegreesToRadians(_cameraPitch);

            Vector3 eyeOffset = new Vector3(
                _cameraDist * MathF.Sin(radYaw) * MathF.Cos(radPitch),
                -_cameraDist * MathF.Cos(radYaw) * MathF.Cos(radPitch),
                _cameraDist * MathF.Sin(radPitch)
            );
            Vector3 eye = _cameraTarget + _cameraPan + eyeOffset;
            Matrix4 view = Matrix4.LookAt(eye, _cameraTarget + _cameraPan, Vector3.UnitZ);
            Matrix4 invViewProj = Matrix4.Invert(view * proj);

            float xNdc = (2.0f * mouseX / glControl.Width) - 1.0f;
            float yNdc = 1.0f - (2.0f * mouseY / glControl.Height);

            Vector4 nearClip = new Vector4(xNdc, yNdc, -1.0f, 1.0f) * invViewProj;
            Vector4 farClip = new Vector4(xNdc, yNdc, 1.0f, 1.0f) * invViewProj;
            if (nearClip.W == 0f || farClip.W == 0f) return false;

            Vector3 rayStart = nearClip.Xyz / nearClip.W;
            Vector3 rayEnd = farClip.Xyz / farClip.W;
            Vector3 rayDir = (rayEnd - rayStart).Normalized();

            var verts = (_isAnimTesting && _animBaseVertices != null) ? _animBaseVertices :
                        ((_isClothingAdaptMode && _adaptedVertices != null) ? _adaptedVertices : _baseVertices);
            if (verts != null && _indices != null && _indices.Length >= 3)
            {
                float closestT = float.MaxValue;
                bool found = false;
                int bestVertex = -1;

                for (int i = 0; i < _indices.Length; i += 3)
                {
                    int i0 = _indices[i];
                    int i1 = _indices[i + 1];
                    int i2 = _indices[i + 2];
                    if (i0 < 0 || i0 >= verts.Length || i1 < 0 || i1 >= verts.Length || i2 < 0 || i2 >= verts.Length) continue;

                    var v0 = verts[i0];
                    var v1 = verts[i1];
                    var v2 = verts[i2];

                    if (RayIntersectsTriangle(rayStart, rayDir, v0, v1, v2, out float t))
                    {
                        if (t > 0.01f && t < closestT)
                        {
                            closestT = t;
                            found = true;
                            Vector3 hitCand = rayStart + rayDir * t;
                            float d0 = (hitCand - v0).LengthSquared;
                            float d1 = (hitCand - v1).LengthSquared;
                            float d2 = (hitCand - v2).LengthSquared;
                            int bestV = i0;
                            float minD = d0;
                            if (d1 < minD) { minD = d1; bestV = i1; }
                            if (d2 < minD) { minD = d2; bestV = i2; }
                            bestVertex = bestV;
                        }
                    }
                }

                if (found)
                {
                    hitPoint = rayStart + rayDir * closestT;
                    _brushClosestVertex = bestVertex;
                    return true;
                }
            }

            // Fallback: intersect with plane through active marker or camera target perpendicular to camera view ray
            Vector3 planePoint = (_selectedMarkerIndex >= 0 && _selectedMarkerIndex < _markers.Count)
                ? _markers[_selectedMarkerIndex].Position
                : (_cameraTarget + _cameraPan);
            Vector3 planeNormal = -rayDir;
            float denom = Vector3.Dot(planeNormal, rayDir);
            if (Math.Abs(denom) > 1e-4f)
            {
                float t = Vector3.Dot(planePoint - rayStart, planeNormal) / denom;
                if (t > 0f)
                {
                    hitPoint = rayStart + rayDir * t;
                    if (verts != null && verts.Length > 0)
                    {
                        int bestV = -1;
                        float bestDistSq = float.MaxValue;
                        for (int vi = 0; vi < verts.Length; vi++)
                        {
                            float d = (verts[vi] - hitPoint).LengthSquared;
                            if (d < bestDistSq)
                            {
                                bestDistSq = d;
                                bestV = vi;
                            }
                        }
                        _brushClosestVertex = bestV;
                    }
                    return true;
                }
            }

            return false;
        }

        private static bool RayIntersectsTriangle(Vector3 rayOrigin, Vector3 rayDir, Vector3 v0, Vector3 v1, Vector3 v2, out float t)
        {
            t = 0f;
            Vector3 edge1 = v1 - v0;
            Vector3 edge2 = v2 - v0;
            Vector3 h = Vector3.Cross(rayDir, edge2);
            float a = Vector3.Dot(edge1, h);

            if (a > -1e-6f && a < 1e-6f) return false;

            float f = 1.0f / a;
            Vector3 s = rayOrigin - v0;
            float u = f * Vector3.Dot(s, h);

            if (u < 0.0f || u > 1.0f) return false;

            Vector3 q = Vector3.Cross(s, edge1);
            float v = f * Vector3.Dot(rayDir, q);

            if (v < 0.0f || u + v > 1.0f) return false;

            t = f * Vector3.Dot(edge2, q);
            return t > 1e-5f;
        }

        private void ApplyWeightBrushAtScreen(int mouseX, int mouseY)
        {
            if (RaycastMeshSurface(mouseX, mouseY, out Vector3 hitPoint))
            {
                _brush3DPos = hitPoint;
                _hasBrush3DHit = true;
                ApplyWeightBrushAt3DPos(hitPoint);
            }
        }

        private void ApplyWeightBrushAt3DPos(Vector3 hitPoint)
        {
            if (_previewModel == null || _previewModel.Bones.Count == 0 || _rawSkin == null) return;
            int boneIdx = GetActiveBrushBoneIndex();
            if (boneIdx < 0) return;

            float radius = (float)nudBrushRadius.Value;
            float power = (float)nudBrushPower.Value;
            int mode = cmbBrushMode.SelectedIndex;
            bool mirror = chkBrushMirror.Checked;

            var modifiedIndices = ApplyBrushToVertices(hitPoint, boneIdx, radius, power, mode);

            if (mirror && modifiedIndices != null && modifiedIndices.Count > 0)
            {
                int symBoneIdx = GetSymmetricBoneIndex(boneIdx);
                if (symBoneIdx >= 0)
                {
                    foreach (int vi in modifiedIndices)
                    {
                        int symVi = GetSymmetricVertexIndex(vi);
                        if (symVi >= 0 && symVi < _rawSkin.Length)
                        {
                            float w = GetVertexWeight(vi, boneIdx);
                            SetVertexWeight(symVi, symBoneIdx, w);
                        }
                    }
                }
            }

            _hasManualSkinWeights = true;
            if (chkForceAutoSkin != null && chkForceAutoSkin.Checked)
            {
                chkForceAutoSkin.Checked = false;
            }

            if (chkHeatmap != null && chkHeatmap.Checked)
            {
                UpdateHeatmapColors();
            }
            if (_isClothingAdaptMode)
            {
                UpdateClothingAdaptationDeformation();
            }
            RefreshAnimatedPoseIfTesting();
            glControl.Invalidate();
        }

        private List<int>? ApplyBrushToVertices(Vector3 center, int boneIdx, float radius, float power, int mode)
        {
            var verts = (_isAnimTesting && _animBaseVertices != null) ? _animBaseVertices :
                        ((_isClothingAdaptMode && _adaptedVertices != null) ? _adaptedVertices : _baseVertices);
            if (verts == null || _rawSkin == null) return null;

            float r2 = radius * radius;
            var inRangeIndices = new List<int>();

            for (int i = 0; i < verts.Length; i++)
            {
                float d2 = (verts[i] - center).LengthSquared;
                if (d2 <= r2) inRangeIndices.Add(i);
            }

            if (inRangeIndices.Count == 0) return null;

            if (mode == 2) // Smooth
            {
                float sumW = 0f;
                foreach (int vi in inRangeIndices)
                {
                    sumW += GetVertexWeight(vi, boneIdx);
                }
                float avgW = sumW / inRangeIndices.Count;

                foreach (int vi in inRangeIndices)
                {
                    float dist = (verts[vi] - center).Length;
                    float factor = MathF.Max(0f, 1.0f - (dist / radius)) * power * 0.25f;
                    float curW = GetVertexWeight(vi, boneIdx);
                    float newW = MathHelper.Lerp(curW, avgW, factor);
                    SetVertexWeight(vi, boneIdx, newW);
                }
            }
            else if (mode == 0) // Add (+)
            {
                foreach (int vi in inRangeIndices)
                {
                    float dist = (verts[vi] - center).Length;
                    float factor = MathF.Max(0f, 1.0f - (dist / radius)) * power * 0.12f;
                    float curW = GetVertexWeight(vi, boneIdx);
                    float newW = Math.Min(1.0f, curW + factor);
                    SetVertexWeight(vi, boneIdx, newW);
                }
            }
            else if (mode == 1) // Subtract / Erase (-)
            {
                foreach (int vi in inRangeIndices)
                {
                    float dist = (verts[vi] - center).Length;
                    float factor = MathF.Max(0f, 1.0f - (dist / radius)) * power * 0.12f;
                    float curW = GetVertexWeight(vi, boneIdx);
                    float newW = Math.Max(0.0f, curW - factor);
                    SetVertexWeight(vi, boneIdx, newW);
                }
            }
            else if (mode == 3) // Replace (=)
            {
                foreach (int vi in inRangeIndices)
                {
                    float dist = (verts[vi] - center).Length;
                    float factor = MathF.Max(0f, 1.0f - (dist / radius)) * 0.20f;
                    float curW = GetVertexWeight(vi, boneIdx);
                    float newW = MathHelper.Lerp(curW, power, factor);
                    SetVertexWeight(vi, boneIdx, newW);
                }
            }

            return inRangeIndices;
        }

        private float GetVertexWeight(int vIdx, int boneIdx)
        {
            if (_rawSkin == null || vIdx < 0 || vIdx >= _rawSkin.Length) return 0f;
            var infs = _rawSkin[vIdx];
            if (infs == null) return 0f;
            for (int k = 0; k < infs.Length; k++)
            {
                if (infs[k].BoneId == boneIdx) return infs[k].Weight;
            }
            return 0f;
        }

        private void SetVertexWeight(int vIdx, int boneIdx, float newWeight)
        {
            if (_rawSkin == null || vIdx < 0 || vIdx >= _rawSkin.Length) return;

            newWeight = MathHelper.Clamp(newWeight, 0f, 1f);
            var infList = new List<VertexInfluence>();
            if (_rawSkin[vIdx] != null)
            {
                infList.AddRange(_rawSkin[vIdx]);
            }

            int existingIdx = infList.FindIndex(inf => inf.BoneId == boneIdx);

            if (newWeight >= 0.999f)
            {
                infList.Clear();
                infList.Add(new VertexInfluence { BoneId = boneIdx, Weight = 1.0f });
            }
            else if (newWeight <= 0.0001f)
            {
                if (existingIdx >= 0) infList.RemoveAt(existingIdx);
                float sum = infList.Sum(x => x.Weight);
                if (sum > 0.0001f)
                {
                    for (int k = 0; k < infList.Count; k++)
                    {
                        var inf = infList[k];
                        inf.Weight /= sum;
                        infList[k] = inf;
                    }
                }
            }
            else
            {
                if (existingIdx >= 0)
                {
                    infList[existingIdx] = new VertexInfluence { BoneId = boneIdx, Weight = newWeight };
                }
                else
                {
                    infList.Add(new VertexInfluence { BoneId = boneIdx, Weight = newWeight });
                }

                float sumOthers = 0f;
                for (int k = 0; k < infList.Count; k++)
                {
                    if (infList[k].BoneId != boneIdx) sumOthers += infList[k].Weight;
                }

                float targetOtherSum = 1.0f - newWeight;
                if (sumOthers > 0.0001f)
                {
                    float factor = targetOtherSum / sumOthers;
                    for (int k = 0; k < infList.Count; k++)
                    {
                        if (infList[k].BoneId != boneIdx)
                        {
                            var inf = infList[k];
                            inf.Weight *= factor;
                            infList[k] = inf;
                        }
                    }
                }
                else
                {
                    int parentBone = 0;
                    if (_previewModel != null && boneIdx < _previewModel.Bones.Count && _previewModel.Bones[boneIdx].ParentId >= 0)
                    {
                        parentBone = _previewModel.Bones[boneIdx].ParentId;
                    }
                    if (parentBone != boneIdx)
                    {
                        infList.Add(new VertexInfluence { BoneId = parentBone, Weight = targetOtherSum });
                    }
                }
            }

            infList = infList.Where(x => x.Weight > 0.001f).OrderByDescending(x => x.Weight).Take(4).ToList();
            float total = infList.Sum(x => x.Weight);
            if (total > 0.0001f)
            {
                for (int k = 0; k < infList.Count; k++)
                {
                    var inf = infList[k];
                    inf.Weight /= total;
                    infList[k] = inf;
                }
            }

            _rawSkin[vIdx] = infList.ToArray();

            if (_previewModel != null && _previewModel.Parts.Count > 0)
            {
                int curOffset = 0;
                for (int p = 0; p < _previewModel.Parts.Count; p++)
                {
                    var part = _previewModel.Parts[p];
                    if (vIdx >= curOffset && vIdx < curOffset + part.Vertices.Length)
                    {
                        if (part.Skin != null && (vIdx - curOffset) < part.Skin.Length)
                        {
                            part.Skin[vIdx - curOffset] = _rawSkin[vIdx];
                        }
                        break;
                    }
                    curOffset += part.Vertices.Length;
                }
            }
        }

        private void DrawBrushRing(Matrix4 mvp, Vector3 center, float radius, Vector4 color)
        {
            const int segments = 24;
            var lines = new List<float>();

            // 1. Ring in XY plane
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * MathHelper.TwoPi;
                float a1 = ((i + 1) / (float)segments) * MathHelper.TwoPi;
                lines.Add(center.X + MathF.Cos(a0) * radius);
                lines.Add(center.Y + MathF.Sin(a0) * radius);
                lines.Add(center.Z);
                lines.Add(center.X + MathF.Cos(a1) * radius);
                lines.Add(center.Y + MathF.Sin(a1) * radius);
                lines.Add(center.Z);
            }

            // 2. Ring in XZ plane
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * MathHelper.TwoPi;
                float a1 = ((i + 1) / (float)segments) * MathHelper.TwoPi;
                lines.Add(center.X + MathF.Cos(a0) * radius);
                lines.Add(center.Y);
                lines.Add(center.Z + MathF.Sin(a0) * radius);
                lines.Add(center.X + MathF.Cos(a1) * radius);
                lines.Add(center.Y);
                lines.Add(center.Z + MathF.Sin(a1) * radius);
            }

            // 3. Ring in YZ plane
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * MathHelper.TwoPi;
                float a1 = ((i + 1) / (float)segments) * MathHelper.TwoPi;
                lines.Add(center.X);
                lines.Add(center.Y + MathF.Cos(a0) * radius);
                lines.Add(center.Z + MathF.Sin(a0) * radius);
                lines.Add(center.X);
                lines.Add(center.Y + MathF.Cos(a1) * radius);
                lines.Add(center.Z + MathF.Sin(a1) * radius);
            }

            GL.Disable(EnableCap.DepthTest);
            DrawLinesImmediate(mvp, lines.ToArray(), color, 2.0f);
            GL.Enable(EnableCap.DepthTest);
        }

        private void UpdateHeatmapColors()
        {
            if (_indices == null || _meshVertexCount == 0) return;

            int boneIdx = -1;
            if (_selectedMarkerIndex >= 0 && _selectedMarkerIndex < _markers.Count && _previewModel != null)
            {
                string bName = _markers[_selectedMarkerIndex].BoneName;
                boneIdx = _previewModel.Bones.FindIndex(b => string.Equals(b.Name, bName, StringComparison.OrdinalIgnoreCase));
            }

            var colors = new float[_meshVertexCount * 3];

            for (int i = 0; i < _meshVertexCount; i++)
            {
                int vi = _indices[i];
                float w = 0f;
                if (boneIdx >= 0 && _rawSkin != null && vi >= 0 && vi < _rawSkin.Length && _rawSkin[vi] != null)
                {
                    foreach (var inf in _rawSkin[vi])
                    {
                        if (inf.BoneId == boneIdx)
                        {
                            w = inf.Weight;
                            break;
                        }
                    }
                }

                Vector3 c = WeightToHeatmapColor(w);
                int off = i * 3;
                colors[off + 0] = c.X;
                colors[off + 1] = c.Y;
                colors[off + 2] = c.Z;
            }

            if (!glControl.IsHandleCreated) return;
            try
            {
                glControl.MakeCurrent();
                if (_colorVbo == 0) _colorVbo = GL.GenBuffer();
                GL.BindBuffer(BufferTarget.ArrayBuffer, _colorVbo);
                GL.BufferData(BufferTarget.ArrayBuffer, colors.Length * sizeof(float), colors, BufferUsageHint.DynamicDraw);

                if (_meshVao != 0)
                {
                    GL.BindVertexArray(_meshVao);
                    GL.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), 0);
                    GL.EnableVertexAttribArray(3);
                    GL.BindVertexArray(0);
                }
                GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
            }
            catch { }
        }

        private static Vector3 WeightToHeatmapColor(float w)
        {
            if (w <= 0.001f) return new Vector3(0.12f, 0.15f, 0.35f); // Bleu nuit sombre
            if (w <= 0.25f)
            {
                float t = w / 0.25f;
                return Vector3.Lerp(new Vector3(0.0f, 0.4f, 0.9f), new Vector3(0.0f, 0.85f, 0.85f), t); // Bleu vers Cyan
            }
            if (w <= 0.5f)
            {
                float t = (w - 0.25f) / 0.25f;
                return Vector3.Lerp(new Vector3(0.0f, 0.85f, 0.85f), new Vector3(0.1f, 0.9f, 0.1f), t); // Cyan vers Vert
            }
            if (w <= 0.75f)
            {
                float t = (w - 0.5f) / 0.25f;
                return Vector3.Lerp(new Vector3(0.1f, 0.9f, 0.1f), new Vector3(1.0f, 0.85f, 0.0f), t); // Vert vers Jaune
            }
            {
                float t = Math.Min(1.0f, (w - 0.75f) / 0.25f);
                return Vector3.Lerp(new Vector3(1.0f, 0.85f, 0.0f), new Vector3(1.0f, 0.05f, 0.05f), t); // Jaune vers Rouge vif
            }
        }

        private void CleanupGlResources()
        {
            try
            {
                if (glControl.IsHandleCreated)
                {
                    glControl.MakeCurrent();
                    if (_meshVao != 0) GL.DeleteVertexArray(_meshVao);
                    if (_meshVbo != 0) GL.DeleteBuffer(_meshVbo);
                    if (_colorVbo != 0) GL.DeleteBuffer(_colorVbo);
                    if (_boneVao != 0) GL.DeleteVertexArray(_boneVao);
                    if (_boneVbo != 0) GL.DeleteBuffer(_boneVbo);
                    if (_shaderMeshProg != 0) GL.DeleteProgram(_shaderMeshProg);
                    if (_shaderLineProg != 0) GL.DeleteProgram(_shaderLineProg);
                }
            }
            catch { }
        }
    }
}
