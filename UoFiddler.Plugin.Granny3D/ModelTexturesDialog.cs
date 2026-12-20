using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using OpenTK.Graphics.OpenGL;

namespace UoFiddler.Plugin.Granny3D
{
    /// <summary>
    /// Dialogue pour assigner ou modifier les textures (BaseColor / Diffuse) de chaque mesh d'un character importé (.char).
    /// </summary>
    public class ModelTexturesDialog : Form
    {
        private readonly string _charPath;
        private readonly GrannyModelFile _model;
        private readonly List<LoadedMesh>? _liveMeshes;
        private readonly string _initialFbxDir;
        private readonly string _othersFolder;
        private readonly Func<string, string, int>? _tryLoadTextureFunc;
        private readonly Action? _invalidateGlFunc;
        private readonly Action? _extractPartsAction;

        private DataGridView _dgv = null!;
        private PictureBox _pbPreview = null!;
        private Label _lblPreviewInfo = null!;
        private Button _btnApply = null!;
        private Button _btnCancel = null!;

        // Stocke les chemins en attente de validation : index part -> chemin de fichier choisi (ou "" pour suppression, null si inchangé)
        private readonly Dictionary<int, string?> _pendingTexturePaths = new();
        private readonly Dictionary<int, string?> _pendingNormalPaths = new();

        public ModelTexturesDialog(
            string charPath,
            GrannyModelFile model,
            List<LoadedMesh>? liveMeshes = null,
            string? initialFbxDir = null,
            Func<string, string, int>? tryLoadTextureFunc = null,
            Action? invalidateGlFunc = null,
            Action? extractPartsAction = null)
        {
            _charPath = charPath;
            _model = model;
            _liveMeshes = liveMeshes;
            _initialFbxDir = initialFbxDir ?? string.Empty;
            _othersFolder = Path.GetDirectoryName(charPath) ?? string.Empty;
            _tryLoadTextureFunc = tryLoadTextureFunc;
            _invalidateGlFunc = invalidateGlFunc;
            _extractPartsAction = extractPartsAction;


            InitializeComponentCustom();
            PopulateTable();
        }

        private void InitializeComponentCustom()
        {
            string charName = Path.GetFileNameWithoutExtension(_charPath);
            Text = Localization.TrFmt("tex_dlg_title_fmt", "Textures du Character : {0}", charName);
            Size = new Size(1080, 540);
            MinimumSize = new Size(900, 420);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(30, 30, 30);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9f);

            var pnlTop = new Panel
            {
                Dock = DockStyle.Top,
                Height = 58,
                BackColor = Color.FromArgb(36, 36, 36),
                Padding = new Padding(12, 8, 12, 6)
            };

            var lblTitle = new Label
            {
                Text = Localization.TrFmt("tex_dlg_model_info_fmt", "Modèle : {0}  ({1} mesh{2})", charName, _model.Parts.Count, (_model.Parts.Count > 1 ? "es" : "")),
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = Color.White,
                Dock = DockStyle.Top,
                Height = 22
            };

            var lblSubtitle = new Label
            {
                Text = Localization.Tr("tex_dlg_subtitle", "Assignez une texture BaseColor / Diffuse (PNG, TGA, JPG, BMP) à chaque mesh du modèle, ou extrayez-les d'un FBX."),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.Silver,
                Dock = DockStyle.Top,
                Height = 18
            };

            pnlTop.Controls.Add(lblSubtitle);
            pnlTop.Controls.Add(lblTitle);

            // Panneau droit : aperçu de texture
            var pnlRight = new Panel
            {
                Dock = DockStyle.Right,
                Width = 200,
                BackColor = Color.FromArgb(26, 26, 26),
                Padding = new Padding(10)
            };

            var lblPreviewHeader = new Label
            {
                Text = Localization.Tr("tex_dlg_preview_header", "Aperçu de la texture :"),
                ForeColor = Color.Gainsboro,
                Dock = DockStyle.Top,
                Height = 22,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };

            _pbPreview = new PictureBox
            {
                Dock = DockStyle.Top,
                Height = 180,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.FromArgb(18, 18, 18),
                SizeMode = PictureBoxSizeMode.Zoom
            };

            _lblPreviewInfo = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = Color.Silver,
                Font = new Font("Segoe UI", 8f),
                TextAlign = ContentAlignment.TopCenter,
                Padding = new Padding(0, 8, 0, 0)
            };

            pnlRight.Controls.Add(_lblPreviewInfo);
            pnlRight.Controls.Add(_pbPreview);
            pnlRight.Controls.Add(lblPreviewHeader);

            // Table des meshes
            _dgv = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Color.FromArgb(30, 30, 30),
                GridColor = Color.FromArgb(50, 50, 50),
                BorderStyle = BorderStyle.None,
                AutoGenerateColumns = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                EnableHeadersVisualStyles = false
            };

            _dgv.DefaultCellStyle.BackColor = Color.FromArgb(35, 35, 35);
            _dgv.DefaultCellStyle.ForeColor = Color.Gainsboro;
            _dgv.DefaultCellStyle.SelectionBackColor = Color.FromArgb(55, 65, 80);
            _dgv.DefaultCellStyle.SelectionForeColor = Color.White;

            _dgv.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(45, 45, 45);
            _dgv.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            _dgv.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _dgv.ColumnHeadersHeight = 28;

            var colMesh = new DataGridViewTextBoxColumn
            {
                Name = "colMesh",
                HeaderText = Localization.Tr("tex_col_mesh", "Mesh"),
                Width = 140,
                ReadOnly = true
            };

            var colMat = new DataGridViewTextBoxColumn
            {
                Name = "colMat",
                HeaderText = Localization.Tr("tex_col_material", "Matériau FBX"),
                Width = 120,
                ReadOnly = true
            };

            var colTex = new DataGridViewTextBoxColumn
            {
                Name = "colTex",
                HeaderText = Localization.Tr("tex_col_texture_file", "Fichier Texture"),
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                ReadOnly = true
            };

            var colBrowse = new DataGridViewButtonColumn
            {
                Name = "colBrowse",
                HeaderText = Localization.Tr("tex_col_action", "Action"),
                Text = Localization.Tr("tex_col_browse", "Parcourir..."),
                UseColumnTextForButtonValue = true,
                Width = 95,
                FlatStyle = FlatStyle.Flat
            };

            var colClear = new DataGridViewButtonColumn
            {
                Name = "colClear",
                HeaderText = "",
                Text = Localization.Tr("tex_col_clear", "Retirer"),
                UseColumnTextForButtonValue = true,
                Width = 62,
                FlatStyle = FlatStyle.Flat
            };

            var colNormal = new DataGridViewTextBoxColumn
            {
                Name = "colNormal",
                HeaderText = Localization.Tr("tex_col_normal", "Normal Map"),
                Width = 150,
                ReadOnly = true
            };

            var colBrowseNormal = new DataGridViewButtonColumn
            {
                Name = "colBrowseNormal",
                HeaderText = "",
                Text = Localization.Tr("tex_col_normal_btn", "Normal..."),
                UseColumnTextForButtonValue = true,
                Width = 76,
                FlatStyle = FlatStyle.Flat
            };

            var colClearNormal = new DataGridViewButtonColumn
            {
                Name = "colClearNormal",
                HeaderText = "",
                Text = "✕",
                UseColumnTextForButtonValue = true,
                Width = 30,
                FlatStyle = FlatStyle.Flat
            };

            _dgv.Columns.AddRange(colMesh, colMat, colTex, colBrowse, colClear, colNormal, colBrowseNormal, colClearNormal);

            _dgv.CellContentClick += Dgv_CellContentClick;
            _dgv.SelectionChanged += Dgv_SelectionChanged;

            // Panneau inférieur
            var pnlBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                BackColor = Color.FromArgb(36, 36, 36),
                Padding = new Padding(12, 8, 12, 8)
            };

            _btnApply = new Button
            {
                Text = Localization.Tr("btn_apply_save", "Appliquer et Enregistrer"),
                DialogResult = DialogResult.OK,
                Dock = DockStyle.Right,
                Width = 170,
                BackColor = Color.FromArgb(40, 110, 60),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            _btnApply.Click += BtnApply_Click;

            _btnCancel = new Button
            {
                Text = Localization.Tr("btn_cancel", "Annuler"),
                DialogResult = DialogResult.Cancel,
                Dock = DockStyle.Right,
                Width = 90,
                BackColor = Color.FromArgb(50, 50, 50),
                ForeColor = Color.Gainsboro,
                FlatStyle = FlatStyle.Flat
            };

            var btnExtractFbx = new Button
            {
                Text = Localization.Tr("btn_extract_fbx_tex", "Extraire textures d'un FBX / GLB..."),
                Dock = DockStyle.Left,
                Width = 200,
                BackColor = Color.FromArgb(40, 75, 120),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            btnExtractFbx.Click += BtnExtractFbx_Click;

            var btnOpenFolder = new Button
            {
                Text = Localization.Tr("btn_open_model_folder", "Ouvrir dossier modèle..."),
                Dock = DockStyle.Left,
                Width = 160,
                BackColor = Color.FromArgb(50, 50, 50),
                ForeColor = Color.Gainsboro,
                FlatStyle = FlatStyle.Flat
            };
            btnOpenFolder.Click += (s, e) =>
            {
                try
                {
                    if (Directory.Exists(_othersFolder))
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = _othersFolder,
                            UseShellExecute = true
                        });
                    }
                }
                catch { }
            };

            if (_extractPartsAction != null && _model.Parts.Count > 1)
            {
                var btnExtractMesh = new Button
                {
                    Text = Localization.Tr("menu_extract_parts", "Extraire des pièces vers 'Meshs custom'..."),
                    Dock = DockStyle.Left,
                    Width = 240,
                    BackColor = Color.FromArgb(35, 120, 75),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold)
                };
                btnExtractMesh.Click += (s, e) =>
                {
                    Close();
                    _extractPartsAction();
                };
                pnlBottom.Controls.Add(btnExtractMesh);
                pnlBottom.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
            }

            var btnFlipV = new Button
            {
                Text = Localization.Tr("btn_flip_v", "Inverser UV (V)"),
                Dock = DockStyle.Left,
                Width = 130,
                BackColor = Color.FromArgb(70, 50, 95),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular)
            };
            btnFlipV.Click += BtnFlipV_Click;

            pnlBottom.Controls.Add(btnOpenFolder);
            pnlBottom.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
            pnlBottom.Controls.Add(btnExtractFbx);
            pnlBottom.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
            pnlBottom.Controls.Add(btnFlipV);
            pnlBottom.Controls.Add(_btnCancel);
            pnlBottom.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10 });
            pnlBottom.Controls.Add(_btnApply);


            Controls.Add(_dgv);
            Controls.Add(pnlRight);
            Controls.Add(pnlTop);
            Controls.Add(pnlBottom);
        }

        private void PopulateTable()
        {
            _dgv.Rows.Clear();
            for (int i = 0; i < _model.Parts.Count; i++)
            {
                var part = _model.Parts[i];
                string texDisplay = !string.IsNullOrEmpty(part.TextureName) ? part.TextureName : Localization.Tr("tex_none", "(Aucune texture)");
                string nrmDisplay = !string.IsNullOrEmpty(part.NormalMapName) ? part.NormalMapName : Localization.Tr("tex_normal_none", "(Aucune)");
                int rowIndex = _dgv.Rows.Add(
                    string.IsNullOrEmpty(part.Name) ? $"Mesh_{i + 1}" : part.Name,
                    string.IsNullOrEmpty(part.MaterialName) ? "-" : part.MaterialName,
                    texDisplay,
                    null,
                    null,
                    nrmDisplay);
                _dgv.Rows[rowIndex].Tag = i;
            }

            if (_dgv.Rows.Count > 0)
            {
                _dgv.Rows[0].Selected = true;
                UpdatePreview(0);
            }
        }

        private void Dgv_CellContentClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _model.Parts.Count) return;
            int partIdx = (int)(_dgv.Rows[e.RowIndex].Tag ?? e.RowIndex);

            if (e.ColumnIndex == _dgv.Columns["colBrowse"].Index)
            {
                BrowseTextureForPart(e.RowIndex, partIdx);
            }
            else if (e.ColumnIndex == _dgv.Columns["colClear"].Index)
            {
                ClearTextureForPart(e.RowIndex, partIdx);
            }
            else if (e.ColumnIndex == _dgv.Columns["colBrowseNormal"].Index)
            {
                BrowseNormalForPart(e.RowIndex, partIdx);
            }
            else if (e.ColumnIndex == _dgv.Columns["colClearNormal"].Index)
            {
                ClearNormalForPart(e.RowIndex, partIdx);
            }
            else if (e.ColumnIndex == _dgv.Columns["colNormal"].Index)
            {
                string? nPath = null;
                if (_pendingNormalPaths.TryGetValue(partIdx, out var pendN)) nPath = pendN;
                else if (!string.IsNullOrEmpty(_model.Parts[partIdx].NormalMapName))
                    nPath = Path.Combine(_othersFolder, _model.Parts[partIdx].NormalMapName);
                UpdatePreviewForPath(nPath);
            }
            else if (e.ColumnIndex == _dgv.Columns["colTex"].Index)
            {
                UpdatePreview(partIdx);
            }
        }

        private void BrowseNormalForPart(int rowIndex, int partIdx)
        {
            var part = _model.Parts[partIdx];
            string initDir = (!string.IsNullOrEmpty(_initialFbxDir) && Directory.Exists(_initialFbxDir)) ? _initialFbxDir : _othersFolder;
            using var ofd = new OpenFileDialog
            {
                Title = Localization.TrFmt("tex_choose_normal_fmt", "Choisir une Normal Map pour '{0}'", part.Name),
                Filter = "Images (*.png;*.jpg;*.jpeg;*.tga;*.bmp)|*.png;*.jpg;*.jpeg;*.tga;*.bmp|*.*|*.*",
                InitialDirectory = initDir
            };
            if (ofd.ShowDialog(this) != DialogResult.OK || !File.Exists(ofd.FileName)) return;

            _pendingNormalPaths[partIdx] = ofd.FileName;
            _dgv.Rows[rowIndex].Cells["colNormal"].Value = Path.GetFileName(ofd.FileName) + " " + Localization.Tr("tex_pending_short", "(En attente)");
            _dgv.Rows[rowIndex].DefaultCellStyle.ForeColor = Color.LightSkyBlue;
            UpdatePreviewForPath(ofd.FileName);
        }

        private void ClearNormalForPart(int rowIndex, int partIdx)
        {
            _pendingNormalPaths[partIdx] = string.Empty;
            _dgv.Rows[rowIndex].Cells["colNormal"].Value = Localization.Tr("tex_normal_none_pending", "(Aucune - En attente)");
            _dgv.Rows[rowIndex].DefaultCellStyle.ForeColor = Color.LightCoral;
        }

        private void BrowseTextureForPart(int rowIndex, int partIdx)
        {
            var part = _model.Parts[partIdx];
            string initDir = _othersFolder;
            if (!string.IsNullOrEmpty(_initialFbxDir) && Directory.Exists(_initialFbxDir))
            {
                string texSub = Path.Combine(_initialFbxDir, "textures");
                if (!Directory.Exists(texSub)) texSub = Path.Combine(_initialFbxDir, "Textures");
                initDir = Directory.Exists(texSub) ? texSub : _initialFbxDir;
            }

            using var ofd = new OpenFileDialog
            {
                Title = Localization.TrFmt("tex_choose_diffuse_fmt", "Choisir une texture BaseColor / Diffuse pour '{0}'", part.Name),
                Filter = "Textures & 3D (*.png;*.jpg;*.tga;*.bmp;*.dds;*.fbx;*.glb;*.gltf)|*.png;*.jpg;*.jpeg;*.tga;*.bmp;*.dds;*.fbx;*.glb;*.gltf|Images (*.png;*.jpg;*.tga;*.bmp)|*.png;*.jpg;*.jpeg;*.tga;*.bmp;*.dds|3D (*.fbx;*.glb;*.gltf)|*.fbx;*.glb;*.gltf|*.*|*.*",
                InitialDirectory = initDir
            };

            if (ofd.ShowDialog(this) != DialogResult.OK || !File.Exists(ofd.FileName)) return;

            string selectedFile = ofd.FileName;
            string selectedExt = Path.GetExtension(selectedFile);
            if (string.Equals(selectedExt, ".fbx", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(selectedExt, ".glb", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(selectedExt, ".gltf", StringComparison.OrdinalIgnoreCase))
            {
                var extracted = MixamoCharacterImport.ExtractFbxEmbeddedTextures(selectedFile);
                if (extracted.Count == 0)
                {
                    long sz = new FileInfo(selectedFile).Length;
                    MessageBox.Show(
                        $"Ce fichier FBX '{Path.GetFileName(selectedFile)}' ne contient aucune texture intégrée (taille : {sz / 1024.0:F1} Ko).\n\n" +
                        "Sur Mixamo, téléchargez le modèle avec l'option 'Skin: With Skin' pour inclure les textures dans le FBX.",
                        "Aucune texture trouvée",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                string charName = Path.GetFileNameWithoutExtension(_charPath);
                if (!Directory.Exists(_othersFolder)) Directory.CreateDirectory(_othersFolder);

                string? bestDiffuse = null;
                foreach (var (rawFn, data) in extracted)
                {
                    string cleanFn = Path.GetFileName(rawFn);
                    string destPath = Path.Combine(_othersFolder, $"{charName}_{cleanFn}");
                    File.WriteAllBytes(destPath, data);
                    string fnLower = cleanFn.ToLowerInvariant();
                    if (!fnLower.Contains("normal") && !fnLower.Contains("spec") && !fnLower.Contains("rough") && !fnLower.Contains("metal") && !fnLower.Contains("ao") && !fnLower.Contains("glow"))
                    {
                        if (bestDiffuse == null || fnLower.Contains("diffuse") || fnLower.Contains("basecolor") || fnLower.Contains("albedo") || fnLower.Contains("color"))
                            bestDiffuse = destPath;
                    }
                }

                selectedFile = bestDiffuse ?? Path.Combine(_othersFolder, $"{charName}_{Path.GetFileName(extracted[0].Filename)}");
            }

            _pendingTexturePaths[partIdx] = selectedFile;
            _dgv.Rows[rowIndex].Cells["colTex"].Value = Path.GetFileName(selectedFile) + " (En attente d'enregistrement)";
            _dgv.Rows[rowIndex].DefaultCellStyle.ForeColor = Color.LightGreen;
            UpdatePreviewForPath(selectedFile);
        }

        private void BtnFlipV_Click(object? sender, EventArgs e)
        {
            int selectedPartIdx = -1;
            if (_dgv.CurrentRow != null && _dgv.CurrentRow.Index >= 0 && _dgv.CurrentRow.Index < _model.Parts.Count)
                selectedPartIdx = _dgv.CurrentRow.Index;
            else if (_dgv.SelectedRows.Count > 0 && _dgv.SelectedRows[0].Index >= 0 && _dgv.SelectedRows[0].Index < _model.Parts.Count)
                selectedPartIdx = _dgv.SelectedRows[0].Index;

            int startIdx = (selectedPartIdx >= 0) ? selectedPartIdx : 0;
            int endIdx = (selectedPartIdx >= 0) ? selectedPartIdx + 1 : _model.Parts.Count;

            int flippedCount = 0;
            for (int pIdx = startIdx; pIdx < endIdx; pIdx++)
            {
                var part = _model.Parts[pIdx];
                if (part.UVs != null && part.UVs.Length > 0)
                {
                    for (int v = 0; v < part.UVs.Length; v++)
                        part.UVs[v] = new OpenTK.Mathematics.Vector2(part.UVs[v].X, 1.0f - part.UVs[v].Y);

                    if (_liveMeshes != null)
                    {
                        var lm = (pIdx < _liveMeshes.Count) ? _liveMeshes[pIdx] : _liveMeshes.Find(m => string.Equals(m.Name, part.Name, StringComparison.OrdinalIgnoreCase));
                        if (lm != null)
                        {
                            if (lm.SourceMesh != null && lm.SourceMesh.UVs != null)
                            {
                                lm.SourceMesh.UVs.Clear();
                                lm.SourceMesh.UVs.AddRange(part.UVs);
                            }
                            if (lm.CornerUVs != null && lm.Indices != null && lm.Interleaved != null)
                            {
                                for (int c = 0; c < lm.Indices.Length; c++)
                                {
                                    int vi = lm.Indices[c];
                                    if (vi >= 0 && vi < part.UVs.Length)
                                    {
                                        lm.CornerUVs[c] = part.UVs[vi];
                                        lm.Interleaved[c * 8 + 6] = part.UVs[vi].X;
                                        lm.Interleaved[c * 8 + 7] = part.UVs[vi].Y;
                                    }
                                }
                                if (lm.Vbo > 0)
                                {
                                    OpenTK.Graphics.OpenGL.GL.BindBuffer(OpenTK.Graphics.OpenGL.BufferTarget.ArrayBuffer, lm.Vbo);
                                    OpenTK.Graphics.OpenGL.GL.BufferSubData(OpenTK.Graphics.OpenGL.BufferTarget.ArrayBuffer, IntPtr.Zero, lm.Interleaved.Length * sizeof(float), lm.Interleaved);
                                    OpenTK.Graphics.OpenGL.GL.BindBuffer(OpenTK.Graphics.OpenGL.BufferTarget.ArrayBuffer, 0);
                                }
                            }
                        }
                    }
                    flippedCount++;
                }
            }

            _invalidateGlFunc?.Invoke();
            string targetName = (selectedPartIdx >= 0) ? $"'{_model.Parts[selectedPartIdx].Name}'" : Localization.Tr("tex_all_parts", "toutes les pièces");
            MessageBox.Show(this, Localization.TrFmt("tex_msg_flip_v_fmt", "Coordonnées UV (V) inversées pour {0} ({1} pièce(s)).\nCliquez sur 'Appliquer et Enregistrer' pour enregistrer définitivement dans le fichier .char.", targetName, flippedCount), Localization.Tr("tex_title_flip_v", "Inversion UV"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void BtnExtractFbx_Click(object? sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog
            {
                Title = Localization.Tr("tex_title_extract_fbx", "Sélectionner un fichier FBX / GLB pour extraire ses textures"),
                Filter = "3D (*.fbx;*.glb;*.gltf)|*.fbx;*.glb;*.gltf|FBX (*.fbx)|*.fbx|GLB (*.glb)|*.glb|*.*|*.*",
                InitialDirectory = !string.IsNullOrEmpty(_initialFbxDir) && Directory.Exists(_initialFbxDir) ? _initialFbxDir : string.Empty
            };

            if (ofd.ShowDialog(this) != DialogResult.OK || !File.Exists(ofd.FileName)) return;

            string fbxPath = ofd.FileName;
            var textures = MixamoCharacterImport.ExtractFbxEmbeddedTextures(fbxPath);

            if (textures.Count == 0)
            {
                long sz = new FileInfo(fbxPath).Length;
                MessageBox.Show(
                    $"Aucune texture intégrée n'a été trouvée dans '{Path.GetFileName(fbxPath)}' (taille : {sz / 1024.0:F1} Ko).\n\n" +
                    "Explication :\n" +
                    "Certains modèles FBX sont exportés sans textures intégrées (sans skin ou textures externes).\n" +
                    "• Sur Mixamo : lors du téléchargement, choisissez le format FBX avec l'option 'Skin: With Skin' pour inclure les textures dans le fichier.\n" +
                    "• Si vos textures sont dans un dossier séparé ou un fichier .zip, décompressez-les puis utilisez le bouton 'Parcourir...' pour chaque mesh.",
                    "Aucune texture dans ce FBX",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            string charName = Path.GetFileNameWithoutExtension(_charPath);
            int savedCount = 0;
            var savedFiles = new List<string>();

            if (!Directory.Exists(_othersFolder)) Directory.CreateDirectory(_othersFolder);

            foreach (var (rawFn, data) in textures)
            {
                string cleanFn = Path.GetFileName(rawFn);
                string destName = $"{charName}_{cleanFn}";
                string destPath = Path.Combine(_othersFolder, destName);
                File.WriteAllBytes(destPath, data);
                savedCount++;
                savedFiles.Add(destPath);
            }

            // Auto-assign diffuse/basecolor textures to meshes:
            int assignedCount = 0;
            for (int i = 0; i < _model.Parts.Count; i++)
            {
                var part = _model.Parts[i];
                string mNameLower = (part.Name ?? string.Empty).ToLowerInvariant();
                string matLower = (part.MaterialName ?? string.Empty).ToLowerInvariant();

                string? bestMatch = null;
                int bestScore = 0;

                foreach (var sPath in savedFiles)
                {
                    string fn = Path.GetFileNameWithoutExtension(sPath).ToLowerInvariant();
                    if (fn.Contains("normal") || fn.Contains("spec") || fn.Contains("rough") || fn.Contains("metal") || fn.Contains("ao") || fn.Contains("glow"))
                        continue;

                    int score = 0;
                    if (fn.Contains("diffuse") || fn.Contains("basecolor") || fn.Contains("albedo") || fn.Contains("color")) score += 100;
                    if (!string.IsNullOrEmpty(mNameLower) && fn.Contains(mNameLower)) score += 200;
                    if (!string.IsNullOrEmpty(matLower) && fn.Contains(matLower)) score += 200;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestMatch = sPath;
                    }
                }

                if (bestMatch == null && _model.Parts.Count == 1)
                {
                    foreach (var sPath in savedFiles)
                    {
                        string fn = Path.GetFileNameWithoutExtension(sPath).ToLowerInvariant();
                        if (fn.Contains("normal") || fn.Contains("spec") || fn.Contains("rough") || fn.Contains("metal") || fn.Contains("ao")) continue;
                        bestMatch = sPath;
                        break;
                    }
                }

                if (bestMatch != null)
                {
                    _pendingTexturePaths[i] = bestMatch;
                    for (int r = 0; r < _dgv.Rows.Count; r++)
                    {
                        if ((int)(_dgv.Rows[r].Tag ?? r) == i)
                        {
                            _dgv.Rows[r].Cells["colTex"].Value = Path.GetFileName(bestMatch) + " (Extrait du FBX)";
                            _dgv.Rows[r].DefaultCellStyle.ForeColor = Color.LightGreen;
                            break;
                        }
                    }
                    assignedCount++;
                }
            }

            UpdatePreview(_dgv.SelectedRows.Count > 0 ? (int)(_dgv.SelectedRows[0].Tag ?? _dgv.SelectedRows[0].Index) : 0);

            MessageBox.Show(
                $"{savedCount} texture(s) extraite(s) avec succès depuis le FBX !\n" +
                $"Elles ont été enregistrées dans le dossier du modèle.\n" +
                (assignedCount > 0 ? $"\n{assignedCount} mesh(es) ont été automatiquement associés à leur texture." : "") +
                "\nCliquez sur 'Appliquer et Enregistrer' pour valider.",
                "Extraction réussie",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void ClearTextureForPart(int rowIndex, int partIdx)
        {
            _pendingTexturePaths[partIdx] = string.Empty; // Supprimé
            _dgv.Rows[rowIndex].Cells["colTex"].Value = "(Aucune texture)";
            _dgv.Rows[rowIndex].DefaultCellStyle.ForeColor = Color.OrangeRed;
            UpdatePreviewForPath(null);
        }

        private void Dgv_SelectionChanged(object? sender, EventArgs e)
        {
            if (_dgv.SelectedRows.Count == 0) return;
            int rowIndex = _dgv.SelectedRows[0].Index;
            if (rowIndex >= 0 && rowIndex < _model.Parts.Count)
            {
                int partIdx = (int)(_dgv.Rows[rowIndex].Tag ?? rowIndex);
                UpdatePreview(partIdx);
            }
        }

        private void UpdatePreview(int partIdx)
        {
            if (_pendingTexturePaths.TryGetValue(partIdx, out string? pending))
            {
                UpdatePreviewForPath(pending);
                return;
            }

            var part = _model.Parts[partIdx];
            if (!string.IsNullOrEmpty(part.TextureName))
            {
                string direct = Path.Combine(_othersFolder, part.TextureName);
                if (File.Exists(direct))
                {
                    UpdatePreviewForPath(direct);
                    return;
                }
            }

            UpdatePreviewForPath(null);
        }

        private void UpdatePreviewForPath(string? filePath)
        {
            if (_pbPreview.Image != null)
            {
                var oldImg = _pbPreview.Image;
                _pbPreview.Image = null;
                oldImg.Dispose();
            }

            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                _lblPreviewInfo.Text = Localization.Tr("tex_no_assigned", "Aucune texture assignée");
                return;
            }

            try
            {
                var bmp = Granny3DControl.LoadImageBitmap(filePath);
                if (bmp != null)
                {
                    _pbPreview.Image = bmp;
                    _lblPreviewInfo.Text = $"{Path.GetFileName(filePath)}\n{bmp.Width} x {bmp.Height} px";
                }
                else
                {
                    _lblPreviewInfo.Text = $"{Path.GetFileName(filePath)}\n" + Localization.Tr("tex_preview_unsupported", "(Aperçu non supporté)");
                }
            }
            catch (Exception ex)
            {
                _lblPreviewInfo.Text = Localization.TrFmt("tex_preview_error_fmt", "Erreur aperçu :\n{0}", ex.Message);
            }
        }

        private void BtnApply_Click(object? sender, EventArgs e)
        {
            try
            {
                string charName = Path.GetFileNameWithoutExtension(_charPath);
                bool modified = false;

                foreach (var kvp in _pendingTexturePaths)
                {
                    int partIdx = kvp.Key;
                    string? chosenPath = kvp.Value;
                    if (partIdx < 0 || partIdx >= _model.Parts.Count) continue;
                    var part = _model.Parts[partIdx];

                    if (string.IsNullOrEmpty(chosenPath))
                    {
                        // Retirer texture
                        if (!string.IsNullOrEmpty(part.TextureName))
                        {
                            part.TextureName = string.Empty;
                            modified = true;
                        }
                    }
                    else if (File.Exists(chosenPath))
                    {
                        // Nouvelle texture choisie
                        string ext = Path.GetExtension(chosenPath);
                        string cleanMesh = Granny3DControl.MakeSafeFilename(part.Name, 35);
                        string safeMat = !string.IsNullOrEmpty(part.MaterialName) ? Granny3DControl.MakeSafeFilename(part.MaterialName, 20) : "";
                        if (!string.IsNullOrEmpty(safeMat) && !cleanMesh.Contains(safeMat, StringComparison.OrdinalIgnoreCase))
                            cleanMesh = $"{cleanMesh}_{safeMat}";
                        else if (partIdx > 0 && !cleanMesh.Contains($"p{partIdx + 1}", StringComparison.OrdinalIgnoreCase))
                            cleanMesh = $"{cleanMesh}_p{partIdx + 1}";

                        cleanMesh = Granny3DControl.MakeSafeFilename(cleanMesh, 45);
                        string safeCharName = Granny3DControl.MakeSafeFilename(charName, 30);
                        string destName = $"{safeCharName}_{cleanMesh}{ext}";
                        string destPath = Path.Combine(_othersFolder, destName);

                        if (!string.Equals(chosenPath, destPath, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Copy(chosenPath, destPath, true);
                        }

                        part.TextureName = destName;
                        modified = true;
                    }
                }

                foreach (var kvp in _pendingNormalPaths)
                {
                    int partIdx = kvp.Key;
                    string? chosenPath = kvp.Value;
                    if (partIdx < 0 || partIdx >= _model.Parts.Count) continue;
                    var part = _model.Parts[partIdx];

                    if (string.IsNullOrEmpty(chosenPath))
                    {
                        if (!string.IsNullOrEmpty(part.NormalMapName))
                        {
                            part.NormalMapName = string.Empty;
                            modified = true;
                        }
                    }
                    else if (File.Exists(chosenPath))
                    {
                        string ext = Path.GetExtension(chosenPath);
                        string cleanMesh = Granny3DControl.MakeSafeFilename(part.Name, 35);
                        string safeCharName = Granny3DControl.MakeSafeFilename(charName, 30);
                        string destName = $"{safeCharName}_{cleanMesh}_normal{ext}";
                        string destPath = Path.Combine(_othersFolder, destName);
                        if (!string.Equals(chosenPath, destPath, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Copy(chosenPath, destPath, true);
                        }
                        part.NormalMapName = destName;
                        modified = true;
                    }
                }

                if (modified)
                {
                    // Réenregistre le fichier .char
                    if (!GrannyModelFile.Save(_model, _charPath))
                    {
                        MessageBox.Show(Localization.Tr("tex_err_save_char", "Impossible d'enregistrer le fichier .char."), Localization.Tr("error", "Erreur"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    // Met à jour les maillages live s'ils sont chargés dans la scène 3D
                    if (_liveMeshes != null && _tryLoadTextureFunc != null)
                    {
                        foreach (var lm in _liveMeshes)
                        {
                            if (string.Equals(lm.SourcePath, _charPath, StringComparison.OrdinalIgnoreCase))
                            {
                                GrannyModelPart? part = null;
                                if (lm.PartIndex >= 0 && lm.PartIndex < _model.Parts.Count)
                                {
                                    part = _model.Parts[lm.PartIndex];
                                }
                                else
                                {
                                    part = _model.Parts.Find(p => string.Equals(p.Name, lm.Name, StringComparison.OrdinalIgnoreCase));
                                }

                                if (part != null)
                                {
                                    if (!string.IsNullOrEmpty(part.TextureName))
                                    {
                                        int newTex = _tryLoadTextureFunc(_charPath, part.TextureName);
                                        if (newTex > 0)
                                        {
                                            if (lm.TextureId > 0 && lm.TextureId != newTex && lm.TextureId != lm.BaseTextureId) GL.DeleteTexture(lm.TextureId);
                                            lm.TextureId = newTex;
                                            lm.BaseTextureId = newTex;
                                            lm.TextureFilePath = Path.Combine(_othersFolder, part.TextureName);
                                            if (lm.BaseTextureBmp != null) { lm.BaseTextureBmp.Dispose(); lm.BaseTextureBmp = null; }
                                            lm.HueId = 0;
                                            lm.HasTexture = true;
                                        }
                                    }
                                    else
                                    {
                                        if (lm.TextureId > 0) GL.DeleteTexture(lm.TextureId);
                                        lm.TextureId = -1;
                                        lm.BaseTextureId = -1;
                                        lm.TextureFilePath = string.Empty;
                                        if (lm.BaseTextureBmp != null) { lm.BaseTextureBmp.Dispose(); lm.BaseTextureBmp = null; }
                                        lm.HueId = 0;
                                        lm.HasTexture = false;
                                    }

                                    // Mettre à jour la Normal Map live
                                    if (!string.IsNullOrEmpty(part.NormalMapName))
                                    {
                                        int newNrm = _tryLoadTextureFunc(_charPath, part.NormalMapName);
                                        if (newNrm > 0)
                                        {
                                            if (lm.NormalTextureId > 0 && lm.NormalTextureId != newNrm) GL.DeleteTexture(lm.NormalTextureId);
                                            lm.NormalTextureId = newNrm;
                                            lm.NormalMapName = part.NormalMapName;
                                            lm.NormalMapFilePath = Path.Combine(_othersFolder, part.NormalMapName);
                                            lm.HasNormalMap = true;
                                        }
                                    }
                                    else if (_pendingNormalPaths.Count > 0)
                                    {
                                        if (lm.NormalTextureId > 0) GL.DeleteTexture(lm.NormalTextureId);
                                        lm.NormalTextureId = -1;
                                        lm.NormalMapName = string.Empty;
                                        lm.NormalMapFilePath = string.Empty;
                                        lm.HasNormalMap = false;
                                    }
                                }
                            }
                        }
                        _invalidateGlFunc?.Invoke();
                    }
                }

                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(Localization.TrFmt("tex_err_apply_fmt", "Erreur lors de l'application des textures : {0}", ex.Message), Localization.Tr("error", "Erreur"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
