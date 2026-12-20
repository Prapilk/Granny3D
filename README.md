# Granny 3D Viewer — UOFiddler Plugin

![Granny 3D Viewer Preview](screenshot/preview.png)

An advanced, high-performance 3D Granny (`.grn` / UO 3D), Mixamo, and mesh inspection plugin for **[UOFiddler 5.0+](https://github.com/polserver/UOFiddler)** (.NET 11) and legacy UOFiddler 4.x (.NET 10).

Designed for Ultima Online shard creators, artists, and modders to inspect, assemble, rig, animate, and export 3D characters, monsters, and equipment directly into classic Ultima Online 2D animations (`.vd` / `anim.mul` / uop).

---

## ✨ Features

### 🎮 1. Real-time OpenGL 3D Engine & Granny Parser
- **Hardware-accelerated rendering** (OpenTK 4.x / OpenGL 3.3+).
- **Native Granny 1.0 support**: reads UO 3D meshes, skeletons, bind poses, and bone animation tracks without external tools.
- **Hierarchical tree navigation**: browse models sorted by category (*Humans*, *Monsters*, *Animals*, *Sea Creatures*, *Equipment*, *Custom Meshes*).
- **Animation player**: complete playback controls (Play, Pause, Stop, Loop, Timeline scrubber, Speed multiplier 0.1x – 3.0x).

### 🎬 2. Ultima Online 2D Isometric Render & Camera
- **2:1 Isometric orthographic camera**: accurate pixel-perfect representation of classic Ultima Online viewing angles.
- **5-direction sheet or single view**: preview directions (South, South-East, East, North-East, North).
- **Precise calibration**:
  - Zoom & inclination angle (26.565°).
  - Vertical scaling & brightness correction.
  - "Feet on red line" grounding.
  - Live reference overlay with classic UO animations (body 400 `c_man` superposition) with opacity and scaling adjustments.
- **Quick Presets**: Instant switching between *Character*, *Monster*, and *Default* camera setups, plus custom Save/Load camera configurations.

### 🛡️ 3. Equipment Attachment, Posing & Cloth Simulation
- **Bone attachment**: attach any clothing, helmet, weapon, or armor piece to any skeleton bone or skin wrap.
- **Transform studio**: live X/Y/Z position offset, 3-axis rotation, scale, and Left ↔ Right mirroring.
- **Geometry enhancements**: mesh subdivision (1 → 4), seam-safe surface smoothing, vertex weld and inner-layer removal.
- **Body anti-clipping**: skinned clothing and armor stay outside the body mesh during animations.
- **Clothing simulation**:
  - Live cloth physics simulation with gravity and stiffness.
  - Mesh-to-mesh body collision push-out margin.
  - Shrink / Sew fitting controls.
  - Cloth baking across full animation cycles.
- **One-click "💾 Figer & Enregistrer"**: bake modifications permanently into the model.

### 👤 4. Multipart Character Studio
- **Composite human characters**: customize Face, Hair, Beard, Torso, and Skin textures simultaneously.
- **Save & Load characters** (`.char` format) to easily reproduce complex multi-part NPC and player configurations.

### ⚡ 5. Mixamo & Custom 3D Import & Auto-Rigging
- **Import FBX / OBJ / DAE / SMD / GLB / glTF** via Assimp, with embedded texture and normal map extraction.
- **Export GLB (glTF 2.0)**: full scene or single model with textures, skeleton and skinning.
- **Mixamo auto-rigging**: retarget Mixamo humanoid skeletons directly onto standard UO skeletons with automatic bone weight transfer.

### 💾 6. Complete `.vd` (Ultima Online Animation) Exporter
- **Animation mapping matrix**: map UO action slots (*Walk*, *Run*, *Idle*, *Combat*, *Attack*, *Cast*, *Die*, etc.) to source animations.
- **Per-action frame control**: customize the exact number of frames per action (e.g. 5, 8, 10 frames) or leave as `Auto` based on clip duration.
- **MUL animation frame copier**: copy the exact frame distribution from any classic UO creature (`anim*.mul`) by selecting its name or Body ID (e.g., Ogre, Centaur, Dragon, Human) for 100% authentic timing in-game.
- **Directional centering & pivot compensation**: perfectly aligned 5-direction isometric rendering. Eliminates lateral shift on quadrupeds, mounts, and centaurs across profile (West) and diagonal (South-West, North-West) views.
- **Smart mount cutout occlusion**: dynamically occludes the rider only during mounted actions (*Walk*, *Run*, *Idle*, *Fidget* on horse) and displays the character unoccluded on all ground actions.
- **Live export preview**: real-time frame-by-frame and direction preview with accurate occluders and grounding before baking.
- **Save / Load mapping profiles**: export configurations can be saved and reused across multiple meshes.
- **Cutout roles**: distinguish visible Body meshes from occluders (Accessory, Mount) for accurate layered rendering.

### 🎨 7. Native Palette & Hue Support (`hues.mul`)
- Direct integration with UOFiddler's `hues.mul`.
- Color picker popup dialog, partial hue mode, and desaturation toggle.

---

## 🆕 What's New in v1.3.0

### 🚀 UOFiddler 5.0 (.NET 11) Compatibility
- **Full support for [UOFiddler 5.0+](https://github.com/polserver/UOFiddler/releases)** targeting `.NET 11.0-windows`, migrated to the new dependency-injected `UltimaClient`, `UoImage` / `Ultima.Gdi`, `HueStore`, `AnimationStore`, and `FrameEdit` APIs.
- **Dual release packages**: a single codebase builds both **`UOFiddler5`** (.NET 11, recommended) and **`UOFiddler4`** (.NET 10, legacy).

### 🌍 Complete Multi-Language UI (English, French, German)
- **100% localized interface** (504 translation keys) covering the main viewport, menus, dialogs (`ModelTexturesDialog`, `FullSetImportDialog`, `VdRemapForm`, `AutoRigDialog`), tooltips, and status messages.
- Live language switching between **🇫🇷 Français**, **🇬🇧 English**, and **🇩🇪 Deutsch** directly from the toolbar (automatically saved).

### 🎥 Viewport, ViewCube & Default Layout
- **Front View by default**: selecting a character, equipment piece, or custom mesh in the Models tree now frames it from the **Front** instead of the back.
- **ViewCube fix**: corrected Z-depth sign and face UVs so the ViewCube always displays the true front face (`DEVANT` / `DERR`) upright.
- **Colliders hidden on model load**: automatic collider fitting now runs silently in the background without enabling the collider overlay on selection.
- **Improved default workspace layout**: the left Models/Animations sidebar is **2x wider** (~540 px) and the **Animations UO 3D** panel is **2x taller** (~44% column height), with reliable splitter persistence in `Granny3D.ini`.

---

## 🆕 Nouveautés v1.2.0

### 📦 Export & Import GLB (glTF 2.0)
- **Export `.glb` de la scène complète** (clic droit → *📦 Exporter la scène en GLB...*) : meshes, UVs, normales, textures embarquées en PNG, squelette complet et skinning, directement utilisable dans Blender, ComfyUI, Unity, etc.
- **Export direct d'un `.grn` / `.char`** : les personnages `H_Male` / `H_Female` sont automatiquement réassemblés (torse, bras, jambes, tête, mains, pieds...) sur leur squelette de 43 os.
- **T-pose jambes droites pour `H_Male`** : le squelette d'origine `H_Male_Lod2.grn` a les pieds resserrés (±5,1 cm). En T-pose et à l'export `.glb`, les jambes sont maintenant écartées comme les équipements `_V2_` (±11 cm), sans aucun impact sur les animations.
- **Import GLB multi-parties** : chaque primitive garde sa propre texture (correction des GLB ComfyUI / Hunyuan3D dont plusieurs matériaux s'appellent `PBR_Material`), skinning glTF lu directement, détection automatique du squelette homme/femme.

### 🎨 Normal Maps (relief PBR)
- **Chargement automatique** de la normal map : `normalTexture` glTF, slot normal FBX/Assimp, ou fichiers `normal_2k.png` / `*_normal.*` placés à côté du modèle.
- **Rendu 100 % GPU** (base tangente calculée dans le shader) : relief + reflet spéculaire en vue 3D, et relief appliqué aussi dans le rendu UO et l'export `.vd`.
- **Réglages** dans le panneau *Caméra (rendu UO)* : *Normal Map (relief)*, *Force relief* (0 à 2,5) et *Inv. Y* (normal maps au format DirectX).
- **Gestionnaire de textures** : nouvelle colonne *Normal Map* (assigner / retirer / prévisualiser), et menu clic droit *Assigner une Normal Map...*. Le format `.char` passe en version 3 (rétrocompatible v1/v2).

### 🧵 Tissu, Robes & Armures
- **Zones de tissu ciblées** : 12 zones anatomiques (cuisses, jambes, pieds, dos, bras...) avec préréglages *Jupe seule*, *Cape/Dos*, *Tout*, *Aucun*, et heatmap des zones.
- **Mode Jupe / Robe élastique** : la robe garde son volume autour du bassin et se déforme proprement autour des jambes au lieu de s'étirer.
- **Souder (Weld)** les sommets proches avec une tolérance en mm (sur tout le mesh ou seulement les zones cochées), en tenant compte des normales pour ne pas coller la doublure intérieure à l'extérieur. Annulable.
- **✂ Retirer la doublure intérieure** des meshes générés par IA (faces internes dupliquées qui déchirent la texture en animation).
- **Collisions plus fiables** : les bras et les mains ne happent plus le tissu des cuisses, et les jambes ne traversent plus l'arrière de la robe sur les sauts / coups de pied (ex. `h_female_Victory`).
- **Les accessoires ne modifient plus le mouvement du personnage** : la hauteur au sol est mesurée uniquement sur le corps, donc une robe longue avec squelette ne fait plus « sauter » le personnage en `walk`.

### 🛡️ Anti-traversée corps (Auto)
- Un vêtement ou une armure skinné qui est propre en T-pose **ne rentre plus dans le corps** en animation (dos sur `Victory`, cuisse arrière en `walk`...), sans Skin Wrap ni simulation de tissu.
- Chaque sommet est lié en T-pose au triangle du corps le plus proche (même membre uniquement), puis maintenu à l'extérieur de la peau à chaque frame. Désactivable via la case *Anti-traversée corps (Auto)*.

### 🔺 Subdivision
- **Subdiviser / Subdiviser + Arrondir fonctionnent sur `H_Male` et `H_Female`** : toutes les parties visibles de la sélection sont subdivisées en un clic (le placeholder caché est ignoré).
- Les bordures entre les parties du corps sont figées pendant l'arrondi : aucune fissure entre torse, bassin, jambes et bras.

### 🧩 Imports & Correctifs divers
- **Textures FBX** : les JPEG embarqués contenant une miniature EXIF ne sont plus tronqués (ex. modèles avec seulement l'œil texturé), et les textures Assimp sont prioritaires pour les références `*0`, `*1`...
- **Rig Studio** : lit la normal map des GLB statiques, garde les poids et squelettes des créatures bipèdes (Ratman, Orc...), boutons *Poser en T-Pose Humaine* et *Figer la pose actuelle comme base*, correction du miroir des ailes.
- **« Attacher à l'os »** propose à nouveau `Bip01 Head`, `CP_Grasp_L/R`... pour `H_Male` / `H_Female`.
- Résolution et conservation des textures TGA des créatures UO dans les `.char`.

---

## 🌟 Nouveautés précédentes

- **Gestion des frames par action & Copie depuis les fichiers MUL** :
  - Ajout d'une colonne *Frames* dédiée dans la matrice d'export `.vd`.
  - Outil intégré de duplication du nombre de frames depuis n'importe quelle créature UO existante (sélection par Body ID ou nom de créature dans les MULs).
  - Mode "Auto" intelligent conservé par défaut, avec protection anti-réentrance lors de la saisie.
- **Correctif d'alignement directionnel & Centrage (.vd & preview)** :
  - Résolution du décalage latéral observé sur les créatures asymétriques le long de l'axe longitudinal (centaures, chevaux, quadrupèdes).
  - L'ancre horizontale $X$ (`centerX`) est désormais rigoureusement verrouillée sur le pivot de rotation normalisé du modèle et le décalage caméra, éliminant tout décalage parasite en vue Ouest / profil.
  - Correspondance exacte pixel par pixel entre la fenêtre de prévisualisation et le fichier `.vd` final dans UOFiddler / Ultima Online.
- **Rôle de découpe monture contextuelle (Cutout / Occluder)** :
  - Les montures sélectionnées en tant qu'occulteurs ne masquent désormais le cavalier que sur les actions montées (actions 23-29 et UOP 29-31), laissant les actions à pied totalement libres d'occlusion.
  - Synchronisation en direct dans la fenêtre de prévisualisation d'export.

---

## 🚀 Installation & Requirements

### 1. What You Need to Download

#### Option 1 — UOFiddler 5.0+ (Recommended)
1. **UOFiddler 5.0+**: Download the latest release from **[polserver/UOFiddler Releases](https://github.com/polserver/UOFiddler/releases)** (e.g. `UOFiddler-5.0.0.zip`) and extract it.
2. **.NET 11 Desktop Runtime (x64)**: Required to run UOFiddler 5.0+ and the plugin. Download from **[Microsoft .NET 11 Download](https://dotnet.microsoft.com/en-us/download/dotnet/11.0)** *(select **.NET Desktop Runtime 11.0.x — Windows x64**)*.
3. **Granny 3D Viewer Plugin**: Download **`UoFiddler.Plugin.Granny3D-vX.X.X-UOFiddler5.zip`** from **[GitHub Releases](https://github.com/Prapilk/Granny3D/releases)**.

#### Option 2 — Legacy UOFiddler 4.20–4.29
1. **UOFiddler 4.x**: Download from **[polserver/UOFiddler Releases](https://github.com/polserver/UOFiddler/releases)**.
2. **.NET 10 Desktop Runtime (x64)**: Download from **[Microsoft .NET 10 Download](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)** *(select **.NET Desktop Runtime 10.0.x — Windows x64**)*.
3. **Granny 3D Viewer Plugin**: Download **`UoFiddler.Plugin.Granny3D-vX.X.X-UOFiddler4.zip`** from **[GitHub Releases](https://github.com/Prapilk/Granny3D/releases)**.

---

### 2. Quick Install (Pre-Built Release — Recommended) 🛡️

Official releases are **automatically built by GitHub Actions** directly from this public repository so every archive is clean and verifiable.

1. Extract the downloaded plugin ZIP directly into your UOFiddler **`plugins/`** folder (e.g. `UOFiddler-5.0.0\plugins\`).
   > *All required files (`UoFiddler.Plugin.Granny3D.dll`, `Languages/` with `en.json` / `fr.json` / `de.json`, `OpenTK.*.dll`, `AssimpNet.dll`, `assimp.dll`, `glfw3.dll`) are included in the ZIP.*
2. Launch **UOFiddler**.
3. Go to:
   ```
   Plugins ➔ Manage
   ```
4. Check **Granny 3D Viewer** (restart UOFiddler if prompted). The **`3D Viewer (.grn)`** tab will appear!
5. *(Optional)* Select your preferred language (**English**, **Français**, or **Deutsch**) in the plugin toolbar.

---

### 3. Build from Source (For Developers) 🛠️

1. **Install the SDK**:
   - [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) for UOFiddler 5.0+
   - [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) for UOFiddler 4.x
2. **Clone the repository**:
   ```bash
   git clone https://github.com/Prapilk/Granny3D.git
   cd Granny3D
   ```
3. **Build**:
   - **For UOFiddler 5.0+ (.NET 11)** *(point `UoFiddler5Dir` to your extracted UOFiddler 5 folder)*:
     ```bash
     dotnet build UoFiddler.Plugin.Granny3D/UoFiddler.Plugin.Granny3D.csproj -c Release -p:TargetUOFiddler5=true -p:UoFiddler5Dir="C:\Path\To\UOFiddler-5.0.0\"
     ```
   - **For UOFiddler 4.x (.NET 10)**:
     ```bash
     dotnet build UoFiddler.Plugin.Granny3D/UoFiddler.Plugin.Granny3D.csproj -c Release
     ```

---

## 🔒 Security & Transparency
- **Zero opaque third-party binaries in source control**: only C# source code and JSON language files are committed.
- **Public automated CI/CD builds**: every release is compiled on GitHub Actions runners directly from the tagged commit; full build logs are publicly visible under the **Actions** tab.

---

## 🛠️ System Requirements

- **Operating System**: Windows 10 / 11 (x64)
- **Host Application**: [UOFiddler 5.0+](https://github.com/polserver/UOFiddler/releases) (.NET 11) or UOFiddler 4.20–4.29 (.NET 10)
- **Runtime**: [.NET 11.0 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) *(or .NET 10.0 for UOFiddler 4.x)*
- **Graphics**: OpenGL 3.3+ compatible GPU

---

## 📁 Repository Structure

```
├── UoFiddler.Plugin.Granny3D/     # Main plugin codebase
│   ├── Granny3DControl.cs         # Core UI and rendering viewport
│   ├── GrannyFormatParser.cs      # Native Granny 1.0 (.grn) file parser
│   ├── GrannyViewerPluginBase.cs  # UOFiddler plugin entry point & native loader
│   ├── VdExport.cs                # .vd animation exporter
│   ├── VdRemapForm.cs             # Animation mapping & export dialog
│   ├── AutoRigDialog.cs           # Auto-rigging & bone retargeting
│   ├── GlbExporter.cs             # glTF 2.0 binary (.glb) exporter
│   ├── GrannyModelFile.cs         # .char custom model format (v3)
│   ├── ModelTexturesDialog.cs     # Texture & normal map manager
│   └── MixamoCharacterImport.cs   # Mixamo / FBX / GLB character importer
├── screenshot/
│   └── preview.png                # Plugin interface screenshot
└── README.md
```

---

## 📜 Credits & License

- **Antigravity / Prapilk** — Granny 3D Viewer plugin & modernization for .NET 10.
- Based on original Iris GrannyViewer research (SiENcE, Choi, Iris Team).
- Compatible with **Asylum UOFiddler**.
