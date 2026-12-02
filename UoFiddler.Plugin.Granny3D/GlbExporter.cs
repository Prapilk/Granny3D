using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Drawing;
using System.Drawing.Imaging;
using OpenTK.Mathematics;

namespace UoFiddler.Plugin.Granny3D
{
    /// <summary>
    /// Exportateur autonome glTF 2.0 Binary (.glb) pour les modèles UO Granny (.grn), .char et LoadedMesh.
    /// Exporte le mesh (sommets, normales, UVs, triangles), la texture (embarquée en PNG) et le squelette (os, skinning).
    /// </summary>
    public static class GlbExporter
    {
        public class GlbPartData
        {
            public string Name { get; set; } = "MeshPart";
            public Vector3[] Vertices { get; set; } = Array.Empty<Vector3>();
            public Vector3[]? Normals { get; set; }
            public Vector2[]? UVs { get; set; }
            public int[] Indices { get; set; } = Array.Empty<int>();
            public VertexInfluence[][]? Skin { get; set; }
            public string? TexturePath { get; set; }
            public Bitmap? TextureImage { get; set; }
            public Vector3 Color { get; set; } = new Vector3(0.72f, 0.66f, 0.55f);
        }

        public class GlbModelData
        {
            public string Name { get; set; } = "Model";
            public List<GlbPartData> Parts { get; set; } = new List<GlbPartData>();
            public List<GrannyBone> Bones { get; set; } = new List<GrannyBone>();
        }

        /// <summary>
        /// Exporte un fichier modèle (.grn, .char, .fbx, .obj) en GLB.
        /// </summary>
        public static bool ExportModelFile(string modelPath, string outGlbPath, Func<string, string?, string?>? resolveTextureFunc, out string? error)
        {
            error = null;
            if (string.IsNullOrEmpty(modelPath) || !File.Exists(modelPath))
            {
                error = $"Fichier source introuvable : {modelPath}";
                return false;
            }

            try
            {
                string ext = Path.GetExtension(modelPath).ToLowerInvariant();
                var data = new GlbModelData
                {
                    Name = Path.GetFileNameWithoutExtension(modelPath)
                };

                if (ext == GrannyModelFile.Extension) // .char
                {
                    var charModel = GrannyModelFile.Load(modelPath);
                    if (charModel == null || charModel.Parts.Count == 0)
                    {
                        error = "Impossible de charger le fichier .char ou aucun mesh présent.";
                        return false;
                    }
                    data.Bones = charModel.Bones ?? new List<GrannyBone>();
                    foreach (var part in charModel.Parts)
                    {
                        string? texPath = null;
                        if (!string.IsNullOrEmpty(part.TextureName) && resolveTextureFunc != null)
                            texPath = resolveTextureFunc(modelPath, part.TextureName);

                        data.Parts.Add(new GlbPartData
                        {
                            Name = !string.IsNullOrEmpty(part.Name) ? part.Name : "Part",
                            Vertices = part.Vertices,
                            Normals = part.Normals,
                            UVs = part.UVs,
                            Indices = part.Indices,
                            Skin = part.Skin,
                            TexturePath = texPath,
                            Color = part.Color
                        });
                    }
                }
                else if (ext == ".grn") // .grn
                {
                    var parser = new GrannyFormatParser();
                    if (!parser.Load(modelPath))
                    {
                        error = "Échec de lecture du fichier Granny (.grn).";
                        return false;
                    }

                    data.Bones = parser.Bones ?? new List<GrannyBone>();

                    // Vérifier si c'est un placeholder humain (H_Male / H_Female) dont le corps est composé de parties séparées
                    if (IsHumanPlaceholder(modelPath, out bool female))
                    {
                        string dir = Path.GetDirectoryName(modelPath) ?? "";
                        string parentDir = Path.GetDirectoryName(dir) ?? "";
                        string othersDir = Path.Combine(parentDir, "Others");
                        if (!Directory.Exists(othersDir))
                        {
                            othersDir = Path.Combine(dir, "Others");
                        }
                        if (!Directory.Exists(othersDir) && Directory.Exists(@"d:\Games\sphere\PROGRAMMES\3D_UO\Models\Others"))
                        {
                            othersDir = @"d:\Games\sphere\PROGRAMMES\3D_UO\Models\Others";
                        }

                        if (Directory.Exists(othersDir))
                        {
                            string prefix = female ? "H_Female_" : "H_Male_";
                            var humanParts = new (string slot, string file)[]
                            {
                                ("torso", prefix + "Torso_V2_LOD2.grn"),
                                ("neck", prefix + "Neck_V2_LOD2.grn"),
                                ("head", prefix + "Head_V2_LOD2.grn"),
                                ("ears", prefix + "Ears_V2_LOD2.grn"),
                                ("uarms", prefix + "UArms_V2_LOD2.grn"),
                                ("farms", prefix + "FArms_V2_LOD2.grn"),
                                ("hands", prefix + "Hands_V2_LOD2.grn"),
                                ("ulegs", prefix + "ULegs_V2_LOD2.grn"),
                                ("llegs", prefix + "LLegs_V2_LOD2.grn"),
                                ("feet", prefix + "Feet_V2_LOD2.grn"),
                                ("pelvis", prefix + "Pelvis_V2_LOD2.grn"),
                                ("face", prefix + "Face_01_V2_LOD2.grn"),
                            };

                            var hostByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < data.Bones.Count; i++) hostByName[data.Bones[i].Name] = i;

                            foreach (var hp in humanParts)
                            {
                                string partFile = Path.Combine(othersDir, hp.file);
                                if (!File.Exists(partFile)) continue;
                                var partParser = new GrannyFormatParser();
                                if (!partParser.Load(partFile)) continue;

                                string? partTex = null;
                                if (!string.IsNullOrEmpty(partParser.TextureName) && resolveTextureFunc != null)
                                    partTex = resolveTextureFunc(partFile, partParser.TextureName);

                                for (int pm = 0; pm < partParser.Meshes.Count; pm++)
                                {
                                    var pMesh = partParser.Meshes[pm];
                                    if (pMesh.Vertices.Count == 0 || pMesh.Indices.Count == 0) continue;

                                    // Remapper les influences vers le squelette hôte
                                    var remappedSkin = new List<VertexInfluence[]>();
                                    foreach (var infs in pMesh.Skin)
                                    {
                                        if (infs == null || infs.Length == 0)
                                        {
                                            remappedSkin.Add(Array.Empty<VertexInfluence>());
                                            continue;
                                        }
                                        var newInfs = new List<VertexInfluence>();
                                        foreach (var inf in infs)
                                        {
                                            if (inf.BoneId >= 0 && inf.BoneId < partParser.Bones.Count)
                                            {
                                                string bName = partParser.Bones[inf.BoneId].Name;
                                                if (hostByName.TryGetValue(bName, out int masterId))
                                                    newInfs.Add(new VertexInfluence { BoneId = masterId, Weight = inf.Weight });
                                            }
                                        }
                                        remappedSkin.Add(newInfs.ToArray());
                                    }

                                    // Corner UVs
                                    var cuvs = new Vector2[pMesh.Indices.Count];
                                    bool hasCornerUvs = pMesh.UVIndices != null && pMesh.UVIndices.Count == pMesh.Indices.Count && pMesh.UVs.Count > 0;
                                    for (int c = 0; c < pMesh.Indices.Count; c++)
                                    {
                                        if (hasCornerUvs)
                                        {
                                            int ui = pMesh.UVIndices[c];
                                            if (ui >= 0 && ui < pMesh.UVs.Count) cuvs[c] = pMesh.UVs[ui];
                                        }
                                        else if (pMesh.UVs.Count == pMesh.Vertices.Count)
                                        {
                                            int vi = pMesh.Indices[c];
                                            if (vi >= 0 && vi < pMesh.UVs.Count) cuvs[c] = pMesh.UVs[vi];
                                        }
                                    }

                                    SplitCorners(pMesh.Vertices.ToArray(), pMesh.Indices.ToArray(), cuvs, remappedSkin.ToArray(),
                                        out var vOut, out var nOut, out var uOut, out var iOut, out var sOut);

                                    data.Parts.Add(new GlbPartData
                                    {
                                        Name = $"{hp.slot}",
                                        Vertices = vOut,
                                        Normals = nOut,
                                        UVs = uOut,
                                        Indices = iOut,
                                        Skin = sOut,
                                        TexturePath = partTex
                                    });
                                }
                            }
                        }
                    }

                    // Si pas un placeholder humain ou si des meshes existent directement dans le fichier
                    if (data.Parts.Count == 0)
                    {
                        string? texPath = null;
                        if (!string.IsNullOrEmpty(parser.TextureName) && resolveTextureFunc != null)
                            texPath = resolveTextureFunc(modelPath, parser.TextureName);

                        for (int m = 0; m < parser.Meshes.Count; m++)
                        {
                            var mesh = parser.Meshes[m];
                            if (mesh.Vertices.Count == 0 || mesh.Indices.Count == 0) continue;

                            // Résoudre UVs par coin si nécessaire
                            var cuvs = new Vector2[mesh.Indices.Count];
                            bool hasCornerUvs = mesh.UVIndices != null && mesh.UVIndices.Count == mesh.Indices.Count && mesh.UVs.Count > 0;
                            for (int c = 0; c < mesh.Indices.Count; c++)
                            {
                                if (hasCornerUvs)
                                {
                                    int ui = mesh.UVIndices[c];
                                    if (ui >= 0 && ui < mesh.UVs.Count)
                                        cuvs[c] = mesh.UVs[ui];
                                }
                                else if (mesh.UVs.Count == mesh.Vertices.Count)
                                {
                                    int vi = mesh.Indices[c];
                                    if (vi >= 0 && vi < mesh.UVs.Count)
                                        cuvs[c] = mesh.UVs[vi];
                                }
                            }

                            // Découper les sommets aux coutures UV pour un rendu glTF propre
                            SplitCorners(mesh.Vertices.ToArray(), mesh.Indices.ToArray(), cuvs, mesh.Skin?.ToArray(),
                                out var vOut, out var nOut, out var uOut, out var iOut, out var sOut);

                            // Si le mesh n'a pas de skin (ex: épée de Dawn_Girl) mais que le modèle a un squelette,
                            // attacher automatiquement cet accessoire à l'os le plus proche / socket (ex: Sword01)
                            if ((sOut == null || sOut.Length == 0 || !sOut.Any(x => x != null && x.Length > 0)) && data.Bones.Count > 0)
                            {
                                int attachBone = FindBestAttachmentBone(data.Bones, vOut);
                                if (attachBone >= 0)
                                {
                                    sOut = new VertexInfluence[vOut.Length][];
                                    for (int vi = 0; vi < vOut.Length; vi++)
                                        sOut[vi] = new[] { new VertexInfluence { BoneId = attachBone, Weight = 1.0f } };
                                }
                            }

                            data.Parts.Add(new GlbPartData
                            {
                                Name = parser.Meshes.Count > 1 ? $"{data.Name}_part{m}" : data.Name,
                                Vertices = vOut,
                                Normals = nOut,
                                UVs = uOut,
                                Indices = iOut,
                                Skin = sOut,
                                TexturePath = texPath
                            });
                        }
                    }
                }
                else
                {
                    error = $"Format de modèle non pris en charge pour l'export direct : {ext}";
                    return false;
                }

                ApplyMaleWideLegTPoseToGlbData(data);
                return ExportGlb(data, outGlbPath, out error);
            }
            catch (Exception ex)
            {
                error = $"Erreur d'exportation GLB : {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Exporte la liste des LoadedMesh actuellement affichés dans la scène 3D.
        /// </summary>
        public static bool ExportLoadedMeshes(List<LoadedMesh> meshes, List<GrannyBone>? bones, string outGlbPath, out string? error)
        {
            return ExportLoadedMeshes(meshes, bones, outGlbPath, null, out error);
        }

        /// <summary>
        /// Exporte la liste des LoadedMesh actuellement affichés dans la scène 3D avec résolution de textures.
        /// </summary>
        public static bool ExportLoadedMeshes(List<LoadedMesh> meshes, List<GrannyBone>? bones, string outGlbPath, Func<string, string?, string?>? resolveTextureFunc, out string? error)
        {
            error = null;
            if (meshes == null || meshes.Count == 0)
            {
                error = "Aucun mesh chargé à exporter.";
                return false;
            }

            try
            {
                var data = new GlbModelData
                {
                    Name = Path.GetFileNameWithoutExtension(outGlbPath)
                };

                // Rechercher les os dans les meshes ou la liste passée
                if (bones != null && bones.Count > 0)
                {
                    data.Bones = new List<GrannyBone>(bones);
                }
                else
                {
                    var host = meshes.Find(m => m.Bones != null && m.Bones.Count >= 20)
                        ?? meshes.Find(m => m.Bones != null && m.Bones.Count > 0);
                    if (host != null && host.Bones != null)
                        data.Bones = new List<GrannyBone>(host.Bones);
                }

                var hostByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < data.Bones.Count; i++) hostByName[data.Bones[i].Name] = i;
                Matrix4[]? bindWorld = data.Bones.Count > 0 ? ComputeBindWorldMatrices(data.Bones) : null;

                foreach (var lm in meshes)
                {
                    if (lm.Hidden) continue;
                    if (lm.BaseVertices == null || lm.BaseVertices.Length == 0) continue;

                    Vector3[] vOut;
                    Vector3[] nOut;
                    Vector2[] uOut;
                    int[] iOut;
                    VertexInfluence[][]? sOut;

                    bool hasSkin = lm.Skin != null && lm.Skin.Length > 0 && lm.Skin.Any(x => x != null && x.Length > 0);

                    if (hasSkin)
                    {
                        // Remapper les influences de lm.Bones vers le squelette hôte
                        var remappedSkin = new VertexInfluence[lm.Skin!.Length][];
                        for (int vi = 0; vi < lm.Skin.Length; vi++)
                        {
                            var infs = lm.Skin[vi];
                            if (infs == null || infs.Length == 0) continue;
                            var newInfs = new List<VertexInfluence>();
                            foreach (var inf in infs)
                            {
                                int origId = inf.BoneId;
                                if (origId >= 0 && lm.Bones != null && origId < lm.Bones.Count)
                                {
                                    string bName = lm.Bones[origId].Name;
                                    if (hostByName.TryGetValue(bName, out int masterId))
                                        newInfs.Add(new VertexInfluence { BoneId = masterId, Weight = inf.Weight });
                                    else if (origId < data.Bones.Count)
                                        newInfs.Add(new VertexInfluence { BoneId = origId, Weight = inf.Weight });
                                }
                                else if (origId >= 0 && origId < data.Bones.Count)
                                {
                                    newInfs.Add(new VertexInfluence { BoneId = origId, Weight = inf.Weight });
                                }
                            }
                            if (newInfs.Count > 0) remappedSkin[vi] = newInfs.ToArray();
                        }

                        SplitCorners(lm.BaseVertices, lm.Indices, lm.CornerUVs, remappedSkin,
                            out vOut, out nOut, out uOut, out iOut, out sOut);
                    }
                    else
                    {
                        // Accessoire non skinné (ex: arme, bouclier, chapeau, épée)
                        int targetBoneId = -1;
                        if (!string.IsNullOrEmpty(lm.AttachBoneName) && hostByName.TryGetValue(lm.AttachBoneName, out int foundId))
                        {
                            targetBoneId = foundId;
                        }
                        else if (data.Bones.Count > 0)
                        {
                            targetBoneId = FindBestAttachmentBone(data.Bones, lm.BaseVertices);
                        }

                        if (targetBoneId < 0 && data.Bones.Count > 0) targetBoneId = 0;

                        if (targetBoneId >= 0 && bindWorld != null)
                        {
                            var remappedSkin = new VertexInfluence[lm.BaseVertices.Length][];
                            for (int vi = 0; vi < lm.BaseVertices.Length; vi++)
                                remappedSkin[vi] = new[] { new VertexInfluence { BoneId = targetBoneId, Weight = 1.0f } };

                            if (lm.AttachInBindSpace)
                            {
                                // Sommets déjà dans l'espace bind du corps
                                SplitCorners(lm.BaseVertices, lm.Indices, lm.CornerUVs, remappedSkin,
                                    out vOut, out nOut, out uOut, out iOut, out sOut);
                            }
                            else
                            {
                                // Objet en espace local rigide (autour de 0,0,0) -> placer sur l'os en pose de référence
                                Matrix4 tweak = BuildAttachTweak(lm);
                                Matrix4 boneBind = bindWorld[targetBoneId];
                                Matrix4 localToBind = tweak * boneBind;
                                var placedVerts = new Vector3[lm.BaseVertices.Length];
                                for (int vi = 0; vi < lm.BaseVertices.Length; vi++)
                                    placedVerts[vi] = Vector3.TransformPosition(lm.BaseVertices[vi], localToBind);

                                SplitCorners(placedVerts, lm.Indices, lm.CornerUVs, remappedSkin,
                                    out vOut, out nOut, out uOut, out iOut, out sOut);
                            }
                        }
                        else
                        {
                            SplitCorners(lm.BaseVertices, lm.Indices, lm.CornerUVs, null,
                                out vOut, out nOut, out uOut, out iOut, out sOut);
                        }
                    }

                    Bitmap? bmp = null;
                    string? texPath = lm.TextureFilePath;
                    if (string.IsNullOrEmpty(texPath) || !File.Exists(texPath))
                    {
                        if (resolveTextureFunc != null)
                        {
                            if (!string.IsNullOrEmpty(lm.TextureName))
                                texPath = resolveTextureFunc(lm.SourcePath, lm.TextureName);
                            if ((string.IsNullOrEmpty(texPath) || !File.Exists(texPath)) && !string.IsNullOrEmpty(lm.SkinTexName))
                                texPath = resolveTextureFunc(lm.SourcePath, lm.SkinTexName);
                            if ((string.IsNullOrEmpty(texPath) || !File.Exists(texPath)) && !string.IsNullOrEmpty(lm.SourcePath))
                                texPath = resolveTextureFunc(lm.SourcePath, Path.GetFileNameWithoutExtension(lm.SourcePath));
                        }
                    }

                    data.Parts.Add(new GlbPartData
                    {
                        Name = !string.IsNullOrEmpty(lm.Name) ? lm.Name : "Part",
                        Vertices = vOut,
                        Normals = nOut,
                        UVs = uOut,
                        Indices = iOut,
                        Skin = sOut,
                        TexturePath = texPath,
                        TextureImage = bmp,
                        Color = lm.MeshColor
                    });
                }

                if (data.Parts.Count == 0)
                {
                    error = "Aucun mesh visible à exporter.";
                    return false;
                }

                ApplyMaleWideLegTPoseToGlbData(data);
                return ExportGlb(data, outGlbPath, out error);
            }
            catch (Exception ex)
            {
                error = $"Erreur d'exportation GLB : {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Écrit les données du modèle en fichier binaire glTF 2.0 (.glb).
        /// </summary>
        public static bool ExportGlb(GlbModelData model, string outGlbPath, out string? error)
        {
            error = null;
            if (model == null || model.Parts.Count == 0)
            {
                error = "Le modèle ne contient aucune partie à exporter.";
                return false;
            }

            try
            {
                string? dir = Path.GetDirectoryName(outGlbPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                using var binStream = new MemoryStream();
                using var binWriter = new BinaryWriter(binStream);

                var bufferViews = new List<object>();
                var accessors = new List<object>();
                var images = new List<object>();
                var textures = new List<object>();
                var materials = new List<object>();
                var meshes = new List<object>();
                var nodes = new List<object>();
                var skins = new List<object>();

                // Dictionnaire pour mutualiser les textures
                var textureMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                int GetOrCreateMaterial(GlbPartData part)
                {
                    string key = !string.IsNullOrEmpty(part.TexturePath) ? part.TexturePath :
                                 (part.TextureImage != null ? $"bmp_{part.Name}" : $"col_{part.Color.X:F2}_{part.Color.Y:F2}_{part.Color.Z:F2}");

                    if (textureMap.TryGetValue(key, out int existingMat))
                        return existingMat;

                    Bitmap? bmpToUse = part.TextureImage;
                    bool disposeBmp = false;

                    if (bmpToUse == null && !string.IsNullOrEmpty(part.TexturePath) && File.Exists(part.TexturePath))
                    {
                        bmpToUse = LoadTextureFile(part.TexturePath);
                        if (bmpToUse != null) disposeBmp = true;
                    }

                    if (bmpToUse != null)
                    {
                        try
                        {
                            using var pngMs = new MemoryStream();
                            bmpToUse.Save(pngMs, ImageFormat.Png);
                            byte[] pngBytes = pngMs.ToArray();

                            int texOffset = (int)binStream.Position;
                            binWriter.Write(pngBytes);
                            while (binStream.Position % 4 != 0) binWriter.Write((byte)0);
                            int texLen = pngBytes.Length;

                            int imgBv = bufferViews.Count;
                            bufferViews.Add(new
                            {
                                buffer = 0,
                                byteOffset = texOffset,
                                byteLength = texLen
                            });

                            int imgIdx = images.Count;
                            images.Add(new
                            {
                                bufferView = imgBv,
                                mimeType = "image/png"
                            });

                            int texIdx = textures.Count;
                            textures.Add(new
                            {
                                source = imgIdx,
                                sampler = 0
                            });

                            int matIdx = materials.Count;
                            materials.Add(new
                            {
                                name = $"Mat_{part.Name}",
                                pbrMetallicRoughness = new
                                {
                                    baseColorTexture = new { index = texIdx },
                                    metallicFactor = 0.0f,
                                    roughnessFactor = 0.85f
                                },
                                doubleSided = true
                            });

                            textureMap[key] = matIdx;
                            return matIdx;
                        }
                        finally
                        {
                            if (disposeBmp && bmpToUse != null)
                                bmpToUse.Dispose();
                        }
                    }

                    // Matériau sans texture (couleur unie)
                    int unlitMatIdx = materials.Count;
                    materials.Add(new
                    {
                        name = $"Mat_{part.Name}",
                        pbrMetallicRoughness = new
                        {
                            baseColorFactor = new[] { Math.Clamp(part.Color.X, 0f, 1f), Math.Clamp(part.Color.Y, 0f, 1f), Math.Clamp(part.Color.Z, 0f, 1f), 1.0f },
                            metallicFactor = 0.0f,
                            roughnessFactor = 0.85f
                        },
                        doubleSided = true
                    });
                    textureMap[key] = unlitMatIdx;
                    return unlitMatIdx;
                }

                bool hasBones = model.Bones != null && model.Bones.Count > 0;
                int ibmAccessorIdx = -1;

                if (hasBones)
                {
                    int ibmOffset = (int)binStream.Position;
                    for (int i = 0; i < model.Bones.Count; i++)
                    {
                        var inv = model.Bones[i].InverseBindMatrix;
                        binWriter.Write(inv.M11); binWriter.Write(inv.M12); binWriter.Write(inv.M13); binWriter.Write(inv.M14);
                        binWriter.Write(inv.M21); binWriter.Write(inv.M22); binWriter.Write(inv.M23); binWriter.Write(inv.M24);
                        binWriter.Write(inv.M31); binWriter.Write(inv.M32); binWriter.Write(inv.M33); binWriter.Write(inv.M34);
                        binWriter.Write(inv.M41); binWriter.Write(inv.M42); binWriter.Write(inv.M43); binWriter.Write(inv.M44);
                    }
                    while (binStream.Position % 4 != 0) binWriter.Write((byte)0);
                    int ibmLen = model.Bones.Count * 64;

                    int ibmBv = bufferViews.Count;
                    bufferViews.Add(new
                    {
                        buffer = 0,
                        byteOffset = ibmOffset,
                        byteLength = ibmLen
                    });

                    ibmAccessorIdx = accessors.Count;
                    accessors.Add(new
                    {
                        bufferView = ibmBv,
                        byteOffset = 0,
                        componentType = 5126, // FLOAT
                        count = model.Bones.Count,
                        type = "MAT4"
                    });
                }

                // Exporter chaque part
                var meshNodeIndices = new List<int>();

                for (int pi = 0; pi < model.Parts.Count; pi++)
                {
                    var part = model.Parts[pi];
                    if (part.Vertices == null || part.Vertices.Length == 0 || part.Indices == null || part.Indices.Length == 0)
                        continue;

                    int matIdx = GetOrCreateMaterial(part);

                    // Positions
                    int posOffset = (int)binStream.Position;
                    Vector3 minP = new Vector3(float.MaxValue);
                    Vector3 maxP = new Vector3(float.MinValue);
                    for (int i = 0; i < part.Vertices.Length; i++)
                    {
                        var p = part.Vertices[i];
                        minP = Vector3.ComponentMin(minP, p);
                        maxP = Vector3.ComponentMax(maxP, p);
                        binWriter.Write(p.X); binWriter.Write(p.Y); binWriter.Write(p.Z);
                    }
                    while (binStream.Position % 4 != 0) binWriter.Write((byte)0);
                    int posLen = part.Vertices.Length * 12;

                    int posBv = bufferViews.Count;
                    bufferViews.Add(new { buffer = 0, byteOffset = posOffset, byteLength = posLen, target = 34962 });
                    int posAcc = accessors.Count;
                    accessors.Add(new
                    {
                        bufferView = posBv,
                        byteOffset = 0,
                        componentType = 5126,
                        count = part.Vertices.Length,
                        type = "VEC3",
                        min = new[] { minP.X, minP.Y, minP.Z },
                        max = new[] { maxP.X, maxP.Y, maxP.Z }
                    });

                    // Normales
                    Vector3[] norms = part.Normals ?? Array.Empty<Vector3>();
                    if (norms.Length != part.Vertices.Length)
                        norms = ComputeFlatNormals(part.Vertices, part.Indices);

                    int normOffset = (int)binStream.Position;
                    for (int i = 0; i < norms.Length; i++)
                    {
                        var n = norms[i];
                        binWriter.Write(n.X); binWriter.Write(n.Y); binWriter.Write(n.Z);
                    }
                    while (binStream.Position % 4 != 0) binWriter.Write((byte)0);
                    int normLen = norms.Length * 12;

                    int normBv = bufferViews.Count;
                    bufferViews.Add(new { buffer = 0, byteOffset = normOffset, byteLength = normLen, target = 34962 });
                    int normAcc = accessors.Count;
                    accessors.Add(new
                    {
                        bufferView = normBv,
                        byteOffset = 0,
                        componentType = 5126,
                        count = norms.Length,
                        type = "VEC3"
                    });

                    // UVs
                    Vector2[] uvs = part.UVs ?? Array.Empty<Vector2>();
                    if (uvs.Length != part.Vertices.Length)
                    {
                        uvs = new Vector2[part.Vertices.Length];
                    }

                    int uvOffset = (int)binStream.Position;
                    for (int i = 0; i < uvs.Length; i++)
                    {
                        var u = uvs[i];
                        binWriter.Write(u.X); binWriter.Write(u.Y);
                    }
                    while (binStream.Position % 4 != 0) binWriter.Write((byte)0);
                    int uvLen = uvs.Length * 8;

                    int uvBv = bufferViews.Count;
                    bufferViews.Add(new { buffer = 0, byteOffset = uvOffset, byteLength = uvLen, target = 34962 });
                    int uvAcc = accessors.Count;
                    accessors.Add(new
                    {
                        bufferView = uvBv,
                        byteOffset = 0,
                        componentType = 5126,
                        count = uvs.Length,
                        type = "VEC2"
                    });

                    var primAttributes = new Dictionary<string, int>
                    {
                        ["POSITION"] = posAcc,
                        ["NORMAL"] = normAcc,
                        ["TEXCOORD_0"] = uvAcc
                    };

                    // Skinning (JOINTS_0 & WEIGHTS_0)
                    bool isSkinned = hasBones && part.Skin != null && part.Skin.Length == part.Vertices.Length &&
                                     part.Skin.Any(x => x != null && x.Length > 0);

                    if (isSkinned)
                    {
                        int jointsOffset = (int)binStream.Position;
                        int weightsOffset;

                        // Écriture de JOINTS_0 (ushort)
                        for (int i = 0; i < part.Vertices.Length; i++)
                        {
                            var infs = part.Skin![i];
                            ushort j0 = 0, j1 = 0, j2 = 0, j3 = 0;
                            if (infs != null && infs.Length > 0)
                            {
                                if (infs.Length > 0) j0 = (ushort)Math.Clamp(infs[0].BoneId, 0, model.Bones.Count - 1);
                                if (infs.Length > 1) j1 = (ushort)Math.Clamp(infs[1].BoneId, 0, model.Bones.Count - 1);
                                if (infs.Length > 2) j2 = (ushort)Math.Clamp(infs[2].BoneId, 0, model.Bones.Count - 1);
                                if (infs.Length > 3) j3 = (ushort)Math.Clamp(infs[3].BoneId, 0, model.Bones.Count - 1);
                            }
                            binWriter.Write(j0); binWriter.Write(j1); binWriter.Write(j2); binWriter.Write(j3);
                        }
                        while (binStream.Position % 4 != 0) binWriter.Write((byte)0);
                        int jointsLen = part.Vertices.Length * 8;

                        int jointsBv = bufferViews.Count;
                        bufferViews.Add(new { buffer = 0, byteOffset = jointsOffset, byteLength = jointsLen, target = 34962 });
                        int jointsAcc = accessors.Count;
                        accessors.Add(new
                        {
                            bufferView = jointsBv,
                            byteOffset = 0,
                            componentType = 5123, // UNSIGNED_SHORT
                            count = part.Vertices.Length,
                            type = "VEC4"
                        });

                        // Écriture de WEIGHTS_0 (float)
                        weightsOffset = (int)binStream.Position;
                        for (int i = 0; i < part.Vertices.Length; i++)
                        {
                            var infs = part.Skin![i];
                            float w0 = 0f, w1 = 0f, w2 = 0f, w3 = 0f;
                            if (infs != null && infs.Length > 0)
                            {
                                float sum = 0f;
                                int cnt = Math.Min(4, infs.Length);
                                for (int k = 0; k < cnt; k++) sum += infs[k].Weight;
                                if (sum > 1e-5f)
                                {
                                    if (cnt > 0) w0 = infs[0].Weight / sum;
                                    if (cnt > 1) w1 = infs[1].Weight / sum;
                                    if (cnt > 2) w2 = infs[2].Weight / sum;
                                    if (cnt > 3) w3 = infs[3].Weight / sum;
                                }
                                else
                                {
                                    w0 = 1.0f;
                                }
                            }
                            else
                            {
                                w0 = 1.0f;
                            }
                            binWriter.Write(w0); binWriter.Write(w1); binWriter.Write(w2); binWriter.Write(w3);
                        }
                        while (binStream.Position % 4 != 0) binWriter.Write((byte)0);
                        int weightsLen = part.Vertices.Length * 16;

                        int weightsBv = bufferViews.Count;
                        bufferViews.Add(new { buffer = 0, byteOffset = weightsOffset, byteLength = weightsLen, target = 34962 });
                        int weightsAcc = accessors.Count;
                        accessors.Add(new
                        {
                            bufferView = weightsBv,
                            byteOffset = 0,
                            componentType = 5126, // FLOAT
                            count = part.Vertices.Length,
                            type = "VEC4"
                        });

                        primAttributes["JOINTS_0"] = jointsAcc;
                        primAttributes["WEIGHTS_0"] = weightsAcc;
                    }

                    // Indices
                    int idxOffset = (int)binStream.Position;
                    bool useShortIndices = part.Vertices.Length <= 65535;
                    for (int i = 0; i < part.Indices.Length; i++)
                    {
                        if (useShortIndices)
                            binWriter.Write((ushort)part.Indices[i]);
                        else
                            binWriter.Write((uint)part.Indices[i]);
                    }
                    while (binStream.Position % 4 != 0) binWriter.Write((byte)0);
                    int idxLen = part.Indices.Length * (useShortIndices ? 2 : 4);

                    int idxBv = bufferViews.Count;
                    bufferViews.Add(new { buffer = 0, byteOffset = idxOffset, byteLength = idxLen, target = 34963 });
                    int idxAcc = accessors.Count;
                    accessors.Add(new
                    {
                        bufferView = idxBv,
                        byteOffset = 0,
                        componentType = useShortIndices ? 5123 : 5125, // UNSIGNED_SHORT or UNSIGNED_INT
                        count = part.Indices.Length,
                        type = "SCALAR"
                    });

                    var primObj = new Dictionary<string, object>
                    {
                        ["attributes"] = primAttributes,
                        ["indices"] = idxAcc,
                        ["material"] = matIdx
                    };

                    int meshIdx = meshes.Count;
                    meshes.Add(new
                    {
                        name = part.Name,
                        primitives = new[] { primObj }
                    });

                    // Créer le noeud de ce mesh
                    int meshNodeIdx = nodes.Count;
                    meshNodeIndices.Add(meshNodeIdx);
                    var meshNodeDict = new Dictionary<string, object>
                    {
                        ["name"] = part.Name,
                        ["mesh"] = meshIdx
                    };
                    if (isSkinned)
                    {
                        meshNodeDict["skin"] = 0;
                    }
                    nodes.Add(meshNodeDict);
                }

                // Squelette et hiérarchie
                var rootBoneIndices = new List<int>();
                var jointNodeIndices = new List<int>();

                if (hasBones)
                {
                    int boneNodeStart = nodes.Count;
                    int nb = model.Bones.Count;
                    var children = new List<int>[nb];
                    for (int i = 0; i < nb; i++) children[i] = new List<int>();

                    for (int i = 0; i < nb; i++)
                    {
                        jointNodeIndices.Add(boneNodeStart + i);
                        int p = model.Bones[i].ParentId;
                        if (p >= 0 && p < nb && p != i)
                            children[p].Add(boneNodeStart + i);
                        else
                            rootBoneIndices.Add(boneNodeStart + i);
                    }

                    for (int i = 0; i < nb; i++)
                    {
                        var b = model.Bones[i];
                        var bDict = new Dictionary<string, object>
                        {
                            ["name"] = b.Name,
                            ["translation"] = new[] { b.LocalPosition.X, b.LocalPosition.Y, b.LocalPosition.Z },
                            ["rotation"] = new[] { b.LocalRotation.X, b.LocalRotation.Y, b.LocalRotation.Z, b.LocalRotation.W }
                        };

                        var s = b.LocalScaleShear;
                        if (Math.Abs(s.M11 - 1f) > 1e-4f || Math.Abs(s.M22 - 1f) > 1e-4f || Math.Abs(s.M33 - 1f) > 1e-4f)
                        {
                            bDict["scale"] = new[] { s.M11, s.M22, s.M33 };
                        }

                        if (children[i].Count > 0)
                        {
                            bDict["children"] = children[i];
                        }
                        nodes.Add(bDict);
                    }

                    skins.Add(new
                    {
                        inverseBindMatrices = ibmAccessorIdx,
                        joints = jointNodeIndices,
                        skeleton = rootBoneIndices.Count > 0 ? rootBoneIndices[0] : boneNodeStart
                    });
                }

                // Noeud racine de la scène (oriente le modèle Z-up UO en Y-up glTF standard)
                int sceneRootIdx = nodes.Count;
                var allRootChildren = new List<int>();
                allRootChildren.AddRange(meshNodeIndices);
                allRootChildren.AddRange(rootBoneIndices);

                nodes.Add(new
                {
                    name = "Scene_Root",
                    rotation = new[] { -0.7071068f, 0f, 0f, 0.7071068f }, // -90 deg around X
                    children = allRootChildren
                });

                // glTF JSON root
                var gltfObj = new Dictionary<string, object>
                {
                    ["asset"] = new { generator = "IrisGrannyViewer", version = "2.0" },
                    ["scene"] = 0,
                    ["scenes"] = new[] { new { nodes = new[] { sceneRootIdx } } },
                    ["nodes"] = nodes,
                    ["meshes"] = meshes
                };

                if (skins.Count > 0) gltfObj["skins"] = skins;
                if (materials.Count > 0) gltfObj["materials"] = materials;
                if (textures.Count > 0) gltfObj["textures"] = textures;
                if (images.Count > 0) gltfObj["images"] = images;

                gltfObj["samplers"] = new[] { new { magFilter = 9729, minFilter = 9987, wrapS = 10497, wrapT = 10497 } };
                gltfObj["accessors"] = accessors;
                gltfObj["bufferViews"] = bufferViews;
                gltfObj["buffers"] = new[] { new { byteLength = (int)binStream.Length } };

                string jsonText = JsonSerializer.Serialize(gltfObj);
                byte[] jsonBytes = Encoding.UTF8.GetBytes(jsonText);

                int jsonPad = (4 - (jsonBytes.Length % 4)) % 4;
                int jsonTotalLen = jsonBytes.Length + jsonPad;

                int binPad = (4 - ((int)binStream.Length % 4)) % 4;
                for (int i = 0; i < binPad; i++) binWriter.Write((byte)0);
                int binTotalLen = (int)binStream.Length;

                uint totalFileLength = (uint)(12 + 8 + jsonTotalLen + 8 + binTotalLen);

                using (var glbFs = File.Create(outGlbPath))
                using (var glbBw = new BinaryWriter(glbFs))
                {
                    // GLB Header (12 octets)
                    glbBw.Write(0x46546C67); // "glTF"
                    glbBw.Write((uint)2);    // Version 2
                    glbBw.Write(totalFileLength);

                    // Chunk 0: JSON
                    glbBw.Write((uint)jsonTotalLen);
                    glbBw.Write(0x4E4F534A); // "JSON"
                    glbBw.Write(jsonBytes);
                    for (int i = 0; i < jsonPad; i++) glbBw.Write((byte)0x20); // padding espace

                    // Chunk 1: BIN
                    glbBw.Write((uint)binTotalLen);
                    glbBw.Write(0x004E4942); // "BIN\0"
                    glbBw.Write(binStream.ToArray());
                }

                return true;
            }
            catch (Exception ex)
            {
                error = $"Exception export GLB : {ex.Message}";
                return false;
            }
        }

        private static void SplitCorners(Vector3[] inVerts, int[] inIndices, Vector2[]? inUVs, VertexInfluence[][]? inSkin,
            out Vector3[] outVerts, out Vector3[] outNorms, out Vector2[] outUVs, out int[] outIndices, out VertexInfluence[][]? outSkin)
        {
            int cornerCount = inIndices.Length;
            var vList = new List<Vector3>();
            var uList = new List<Vector2>();
            var sList = inSkin != null ? new List<VertexInfluence[]>() : null;
            var iList = new int[cornerCount];

            var lookup = new Dictionary<(int v, float u, float vCoord), int>();

            for (int c = 0; c < cornerCount; c++)
            {
                int vi = inIndices[c];
                float u = 0f, v = 0f;
                if (inUVs != null && c < inUVs.Length)
                {
                    u = inUVs[c].X;
                    v = inUVs[c].Y;
                }

                var key = (vi, u, v);
                if (!lookup.TryGetValue(key, out int newIdx))
                {
                    newIdx = vList.Count;
                    lookup[key] = newIdx;
                    vList.Add(vi >= 0 && vi < inVerts.Length ? inVerts[vi] : Vector3.Zero);
                    uList.Add(new Vector2(u, v));
                    if (sList != null)
                    {
                        sList.Add((vi >= 0 && vi < inSkin!.Length && inSkin[vi] != null) ? inSkin[vi] : Array.Empty<VertexInfluence>());
                    }
                }
                iList[c] = newIdx;
            }

            outVerts = vList.ToArray();
            outUVs = uList.ToArray();
            outIndices = iList;
            outSkin = sList?.ToArray();
            outNorms = ComputeFlatNormals(outVerts, outIndices);
        }

        private static Vector3[] ComputeFlatNormals(Vector3[] verts, int[] indices)
        {
            var norms = new Vector3[verts.Length];
            for (int t = 0; t + 2 < indices.Length; t += 3)
            {
                int i0 = indices[t], i1 = indices[t + 1], i2 = indices[t + 2];
                if (i0 < 0 || i0 >= verts.Length || i1 < 0 || i1 >= verts.Length || i2 < 0 || i2 >= verts.Length)
                    continue;

                var v0 = verts[i0];
                var v1 = verts[i1];
                var v2 = verts[i2];
                var fn = Vector3.Cross(v1 - v0, v2 - v0);
                if (fn.LengthSquared > 1e-12f) fn.Normalize();
                norms[i0] += fn;
                norms[i1] += fn;
                norms[i2] += fn;
            }
            for (int i = 0; i < norms.Length; i++)
            {
                if (norms[i].LengthSquared > 1e-12f) norms[i].Normalize();
                else norms[i] = Vector3.UnitZ;
            }
            return norms;
        }

        private static Bitmap? LoadTextureFile(string path)
        {
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".tga") return Granny3DControl.LoadTga(path);
                if (ext == ".dds") return Granny3DControl.LoadDds(path);

                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var temp = Image.FromStream(stream);
                return new Bitmap(temp);
            }
            catch
            {
                return null;
            }
        }

        public static bool IsHumanPlaceholder(string path, out bool female)
        {
            female = false;
            if (string.IsNullOrEmpty(path)) return false;
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.Equals("H_Male_Lod2", StringComparison.OrdinalIgnoreCase)) return true;
            if (name.Equals("H_Female_Lod2", StringComparison.OrdinalIgnoreCase)) { female = true; return true; }
            if (name.Equals("H_Male", StringComparison.OrdinalIgnoreCase)) return true;
            if (name.Equals("H_Female", StringComparison.OrdinalIgnoreCase)) { female = true; return true; }
            return false;
        }

        public static Matrix4[] ComputeBindWorldMatrices(List<GrannyBone> bones)
        {
            int n = bones.Count;
            var loc = new Matrix4[n];
            for (int i = 0; i < n; i++)
            {
                loc[i] = new Matrix4(bones[i].LocalScaleShear) *
                         Matrix4.CreateFromQuaternion(bones[i].LocalRotation) *
                         Matrix4.CreateTranslation(bones[i].LocalPosition);
            }
            var w = new Matrix4[n];
            var children = new List<int>[n];
            for (int i = 0; i < n; i++) children[i] = new List<int>();
            var roots = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int p = bones[i].ParentId;
                if (p >= 0 && p < n && p != i) children[p].Add(i);
                else roots.Add(i);
            }
            void Recurse(int idx, Matrix4 parentW)
            {
                w[idx] = loc[idx] * parentW;
                foreach (int c in children[idx]) Recurse(c, w[idx]);
            }
            foreach (int r in roots) Recurse(r, Matrix4.Identity);
            return w;
        }

        /// <summary>
        /// Détecte si un squelette humanoïde a les jambes resserrées vers l'intérieur en T-pose
        /// (ex: H_Male_Lod2.grn avec pieds à ±5.1 cm pour cuisses à ±8.6 cm) et retourne l'angle (radians)
        /// pour obtenir l'écartement naturel de E_Male_Leather01_Pants_V2 (pieds à ±11.0 cm).
        /// Retourne 0 si les jambes sont déjà droites/écartées (H_Female, Leather01_Pants, Mixamo, etc.).
        /// </summary>
        public static float ComputeMaleWideLegSpreadRadians(List<GrannyBone> bones, Matrix4[] bindWorld)
        {
            if (bones == null || bindWorld == null || bones.Count != bindWorld.Length || bones.Count < 10) return 0f;
            int lThigh = -1, rThigh = -1, lFoot = -1, rFoot = -1;
            for (int i = 0; i < bones.Count; i++)
            {
                string n = bones[i].Name;
                if (string.IsNullOrEmpty(n)) continue;
                if (n.Equals("Bip01 L Thigh", StringComparison.OrdinalIgnoreCase)) lThigh = i;
                else if (n.Equals("Bip01 R Thigh", StringComparison.OrdinalIgnoreCase)) rThigh = i;
                else if (n.Equals("Bip01 L Foot", StringComparison.OrdinalIgnoreCase)) lFoot = i;
                else if (n.Equals("Bip01 R Foot", StringComparison.OrdinalIgnoreCase)) rFoot = i;
            }
            if (lThigh < 0 || rThigh < 0 || lFoot < 0 || rFoot < 0) return 0f;

            Vector3 lt = bindWorld[lThigh].Row3.Xyz;
            Vector3 lf = bindWorld[lFoot].Row3.Xyz;
            Vector3 rt = bindWorld[rThigh].Row3.Xyz;
            Vector3 rf = bindWorld[rFoot].Row3.Xyz;

            // Uniquement si les pieds rentrent vers l'intérieur par rapport aux cuisses (H_Male_Lod2)
            if (lt.X > 0.05f && lf.X < lt.X - 0.015f && rt.X < -0.05f && rf.X > rt.X + 0.015f)
            {
                const float targetFootX = 0.110f; // écartement exact de E_Male_Leather01_Pants_V2_LOD2.grn
                float legLen = Math.Max(0.30f, lt.Z - lf.Z);
                float deltaX = targetFootX - lf.X;
                if (deltaX > 0.005f)
                {
                    return (float)Math.Asin(Math.Clamp(deltaX / legLen, 0f, 0.25f));
                }
            }
            return 0f;
        }

        /// <summary>
        /// Applique l'écartement T-pose jambes droites (style E_Male_Leather01_Pants_V2) sur les os
        /// Bip01 L Thigh / Bip01 R Thigh d'une hiérarchie en place (modifie LocalRotation & InverseBindMatrix).
        /// </summary>
        public static bool ApplyMaleWideLegSpreadToBones(List<GrannyBone> bones, float spreadRad, out Matrix4[]? skinDelta)
        {
            skinDelta = null;
            if (bones == null || bones.Count == 0 || spreadRad <= 1e-4f) return false;

            var oldWorld = ComputeBindWorldMatrices(bones);
            int lThigh = -1, rThigh = -1;
            for (int i = 0; i < bones.Count; i++)
            {
                if (bones[i].Name.Equals("Bip01 L Thigh", StringComparison.OrdinalIgnoreCase)) lThigh = i;
                else if (bones[i].Name.Equals("Bip01 R Thigh", StringComparison.OrdinalIgnoreCase)) rThigh = i;
            }
            if (lThigh < 0 && rThigh < 0) return false;

            // Vérification automatique du signe de la rotation autour de +Y pour écarter +X vers +X
            var qTest = Quaternion.FromAxisAngle(Vector3.UnitY, spreadRad);
            Vector3 vTest = Vector3.Transform(new Vector3(0f, 0f, -1f), qTest);
            float signL = vTest.X >= 0f ? 1f : -1f;

            void RotateThigh(int idx, float angle)
            {
                if (idx < 0 || idx >= bones.Count) return;
                var b = bones[idx];
                Matrix4 parentW = (b.ParentId >= 0 && b.ParentId < bones.Count && b.ParentId != idx)
                    ? oldWorld[b.ParentId]
                    : Matrix4.Identity;
                if (Math.Abs(parentW.Determinant) < 1e-6f) return;

                Matrix4 rotW = Matrix4.CreateFromQuaternion(Quaternion.FromAxisAngle(Vector3.UnitY, angle));
                Vector3 pivot = oldWorld[idx].Row3.Xyz;
                Matrix4 wRotOnly = oldWorld[idx];
                wRotOnly.Row3 = new Vector4(0f, 0f, 0f, 1f);
                Matrix4 newWorld = wRotOnly * rotW;
                newWorld.Row3 = new Vector4(pivot, 1f);

                Matrix4 newLocal = newWorld * Matrix4.Invert(parentW);
                b.LocalRotation = newLocal.ExtractRotation();
                b.LocalPosition = newLocal.Row3.Xyz;
            }

            RotateThigh(lThigh, signL * spreadRad);
            RotateThigh(rThigh, -signL * spreadRad);

            var newWorld = ComputeBindWorldMatrices(bones);
            skinDelta = new Matrix4[bones.Count];
            for (int i = 0; i < bones.Count; i++)
            {
                skinDelta[i] = Math.Abs(oldWorld[i].Determinant) > 1e-6f
                    ? Matrix4.Invert(oldWorld[i]) * newWorld[i]
                    : Matrix4.Identity;
                if (Math.Abs(newWorld[i].Determinant) > 1e-6f)
                    bones[i].InverseBindMatrix = Matrix4.Invert(newWorld[i]);
            }
            return true;
        }

        private static void ApplyMaleWideLegTPoseToGlbData(GlbModelData data)
        {
            if (data == null || data.Bones == null || data.Bones.Count < 10) return;
            var oldBind = ComputeBindWorldMatrices(data.Bones);
            float spread = ComputeMaleWideLegSpreadRadians(data.Bones, oldBind);
            if (spread <= 1e-4f) return;

            // Cloner les os pour ne pas modifier les os live du viewer
            var clonedBones = new List<GrannyBone>(data.Bones.Count);
            foreach (var b in data.Bones)
            {
                clonedBones.Add(new GrannyBone
                {
                    Id = b.Id,
                    ParentId = b.ParentId,
                    Name = b.Name,
                    LocalPosition = b.LocalPosition,
                    LocalRotation = b.LocalRotation,
                    LocalScaleShear = b.LocalScaleShear,
                    InverseBindMatrix = b.InverseBindMatrix
                });
            }

            if (!ApplyMaleWideLegSpreadToBones(clonedBones, spread, out var skinDelta) || skinDelta == null) return;
            data.Bones = clonedBones;

            // Déformer les sommets et normales skinnés dans la nouvelle T-pose jambes écartées
            foreach (var part in data.Parts)
            {
                if (part.Vertices == null || part.Skin == null || part.Skin.Length != part.Vertices.Length) continue;
                var newVerts = new Vector3[part.Vertices.Length];
                var newNorms = part.Normals != null && part.Normals.Length == part.Vertices.Length ? new Vector3[part.Normals.Length] : null;
                for (int v = 0; v < part.Vertices.Length; v++)
                {
                    var infs = part.Skin[v];
                    if (infs == null || infs.Length == 0)
                    {
                        newVerts[v] = part.Vertices[v];
                        if (newNorms != null) newNorms[v] = part.Normals![v];
                        continue;
                    }
                    Vector3 vp = Vector3.Zero;
                    Vector3 vn = Vector3.Zero;
                    float wSum = 0f;
                    foreach (var inf in infs)
                    {
                        if (inf.BoneId < 0 || inf.BoneId >= skinDelta.Length || inf.Weight <= 0f) continue;
                        var m = skinDelta[inf.BoneId];
                        vp += Vector3.TransformPosition(part.Vertices[v], m) * inf.Weight;
                        if (newNorms != null) vn += Vector3.TransformNormal(part.Normals![v], m) * inf.Weight;
                        wSum += inf.Weight;
                    }
                    if (wSum > 1e-4f)
                    {
                        newVerts[v] = vp / wSum;
                        if (newNorms != null) newNorms[v] = vn.LengthSquared > 1e-6f ? vn.Normalized() : part.Normals![v];
                    }
                    else
                    {
                        newVerts[v] = part.Vertices[v];
                        if (newNorms != null) newNorms[v] = part.Normals![v];
                    }
                }
                part.Vertices = newVerts;
                if (newNorms != null) part.Normals = newNorms;
            }
        }

        private static int FindBestAttachmentBone(List<GrannyBone> bones, Vector3[] vertices)
        {
            if (bones == null || bones.Count == 0 || vertices == null || vertices.Length == 0) return -1;

            Vector3 c = Vector3.Zero;
            foreach (var v in vertices) c += v;
            c /= vertices.Length;

            var bw = ComputeBindWorldMatrices(bones);
            int best = -1; float bestD = float.MaxValue;
            for (int i = 0; i < bones.Count; i++)
            {
                if (string.IsNullOrEmpty(bones[i].Name)) continue;
                var p = new Vector3(bw[i].M41, bw[i].M42, bw[i].M43);
                float d = (p - c).LengthSquared;
                if (d < bestD) { bestD = d; best = i; }
            }

            string[] socketKeys = { "sword", "weapon", "shield", "bow", "staff", "wand", "axe", "mace", "grasp", "cp_" };
            int socket = -1; float socketD = float.MaxValue;
            for (int i = 0; i < bones.Count; i++)
            {
                string nm = bones[i].Name;
                if (string.IsNullOrEmpty(nm)) continue;
                string lnm = nm.ToLowerInvariant();
                bool isSocket = false;
                foreach (var k in socketKeys) if (lnm.Contains(k)) { isSocket = true; break; }
                if (!isSocket) continue;
                var p = new Vector3(bw[i].M41, bw[i].M42, bw[i].M43);
                float d = (p - c).LengthSquared;
                if (d < socketD) { socketD = d; socket = i; }
            }

            if (socket >= 0 && socketD <= bestD + 0.15f) return socket;
            return best;
        }

        private static Matrix4 BuildAttachTweak(LoadedMesh lm)
        {
            float ps = lm.PartScale == 0f ? 1f : lm.PartScale;
            var s = new Vector3(
                (lm.MirrorX ? -1f : 1f) * ps * (lm.PartScaleVec.X == 0f ? 1f : lm.PartScaleVec.X),
                (lm.MirrorY ? -1f : 1f) * ps * (lm.PartScaleVec.Y == 0f ? 1f : lm.PartScaleVec.Y),
                (lm.MirrorZ ? -1f : 1f) * ps * (lm.PartScaleVec.Z == 0f ? 1f : lm.PartScaleVec.Z));
            Matrix4 scale = Matrix4.CreateScale(s);
            Vector3 rotAngles = lm.MirrorX
                ? new Vector3(lm.AttachRotation.X, -lm.AttachRotation.Y, -lm.AttachRotation.Z)
                : lm.AttachRotation;

            Matrix4 rot = Matrix4.CreateFromQuaternion(Quaternion.FromEulerAngles(
                MathHelper.DegreesToRadians(rotAngles.X),
                MathHelper.DegreesToRadians(rotAngles.Y),
                MathHelper.DegreesToRadians(rotAngles.Z)));

            Vector3 off = lm.MirrorX
                ? new Vector3(-lm.AttachOffset.X, lm.AttachOffset.Y, lm.AttachOffset.Z)
                : lm.AttachOffset;

            Matrix4 tr = Matrix4.CreateTranslation(off);
            return scale * rot * tr;
        }
    }
}

