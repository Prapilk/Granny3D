using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Windows.Forms;
using UoFiddler.Controls.Plugin;
#if NET11_0_OR_GREATER
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
#else
using UoFiddler.Controls.Plugin.Interfaces;
#endif

namespace UoFiddler.Plugin.Granny3D
{
    public class GrannyViewerPluginBase : PluginBase
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        static GrannyViewerPluginBase()
        {
            // UoFiddler charge les plugins via Assembly.LoadFrom : les dépendances
            // gérées (OpenTK, AssimpNet) déposées dans le dossier plugins/ ne sont pas
            // trouvées par le probing standard de .NET. Ce handler les charge
            // depuis le dossier du plugin.
            AssemblyLoadContext.Default.Resolving += OnResolving;

            // Résolution des dépendances natives C/C++ (assimp.dll, glfw3.dll) dans
            // le dossier plugins/ ou sous runtimes/win-x64/native/ pour que le plugin
            // soit 100% autonome et copiable directement dans n'importe quel UOFiddler.
            AssemblyLoadContext.Default.ResolvingUnmanagedDll += OnResolvingUnmanagedDll;

            try
            {
                string dir = Path.GetDirectoryName(typeof(GrannyViewerPluginBase).Assembly.Location);
                if (!string.IsNullOrEmpty(dir))
                {
                    SetDllDirectory(dir);
                }
            }
            catch { }
        }

        private static Assembly OnResolving(AssemblyLoadContext context, AssemblyName assemblyName)
        {
            if (assemblyName?.Name == null)
            {
                return null;
            }

            string dir = Path.GetDirectoryName(typeof(GrannyViewerPluginBase).Assembly.Location);
            if (dir == null)
            {
                return null;
            }

            string path = Path.Combine(dir, assemblyName.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        }

        private static IntPtr OnResolvingUnmanagedDll(Assembly assembly, string unmanagedDllName)
        {
            string dir = Path.GetDirectoryName(typeof(GrannyViewerPluginBase).Assembly.Location);
            if (dir == null) return IntPtr.Zero;

            string[] candidates = new[]
            {
                Path.Combine(dir, unmanagedDllName + ".dll"),
                Path.Combine(dir, unmanagedDllName),
                Path.Combine(dir, "runtimes", "win-x64", "native", unmanagedDllName + ".dll"),
                Path.Combine(dir, "runtimes", "win-x64", "native", unmanagedDllName)
            };

            foreach (var path in candidates)
            {
                if (File.Exists(path) && NativeLibrary.TryLoad(path, out IntPtr handle))
                    return handle;
            }

            return IntPtr.Zero;
        }

        public override string Name { get; } = "Granny 3D Viewer";
        public override string Description { get; } = "Visualise les modèles et animations 3D (.grn) d'UO3D.";
        public override string Author { get; } = "Antigravity";
        public override string Version { get; } = "1.3.0";
#if NET11_0_OR_GREATER
        private readonly UltimaClient _client;
        private readonly AppPaths _appPaths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _profileSettings;
        private readonly FileChangeTracker _fileChangeTracker;
        private readonly AppEvents _appEvents;

        public GrannyViewerPluginBase(
            UltimaClient client,
            AppPaths appPaths,
            AppSettings appSettings,
            ProfileSettings profileSettings,
            FileChangeTracker fileChangeTracker,
            AppEvents appEvents)
        {
            _client = client;
            _appPaths = appPaths;
            _appSettings = appSettings;
            _profileSettings = profileSettings;
            _fileChangeTracker = fileChangeTracker;
            _appEvents = appEvents;
        }
#else
        public override IPluginHost Host { get; set; }
#endif

        public override void Initialize()
        {
#if NET11_0_OR_GREATER
            Granny3DControl.CurrentUltimaClient = _client;
            Granny3DControl.Uof5AppPaths = _appPaths;
            Granny3DControl.Uof5AppSettings = _appSettings;
            Granny3DControl.Uof5ProfileSettings = _profileSettings;
            Granny3DControl.Uof5FileChangeTracker = _fileChangeTracker;
            Granny3DControl.Uof5AppEvents = _appEvents;
#endif
        }

        public override void Unload()
        {
            // Nettoyage si nécessaire
        }

        public override void ModifyTabPages(TabControl tabControl)
        {
            TabPage page = Localization.Bind(new TabPage
            {
                Tag = tabControl.TabCount + 1
            }, "plugin_tab_title", "3D Viewer (.grn)");
#if NET11_0_OR_GREATER
            page.Controls.Add(new Granny3DControl(_client) { Dock = DockStyle.Fill });
#else
            page.Controls.Add(new Granny3DControl { Dock = DockStyle.Fill });
#endif
            tabControl.TabPages.Add(page);
        }

        public override void ModifyPluginToolStrip(ToolStripDropDownButton toolStrip)
        {
            ToolStripMenuItem item = new ToolStripMenuItem
            {
                Text = Localization.Tr("plugin_menu_options", "3D Viewer Options")
            };
            item.Click += (sender, e) => { MessageBox.Show(Localization.Tr("plugin_msg_loaded", "Plugin Granny 3D chargé !")); };
            toolStrip.DropDownItems.Add(item);
        }
    }
}
