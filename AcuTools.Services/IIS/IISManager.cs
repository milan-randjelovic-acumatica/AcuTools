using AcuTools.Services.Common;
using Microsoft.Web.Administration;
using System.ServiceProcess;

namespace AcuTools.Services.IIS
{
    public class IISManager : ICleanupService
    {
        private const string TemporaryAspFiles = "TemporaryAspFiles";
        private readonly IProgress<string>? _progressHandler;

        /// <summary>
        /// Creates a manager that does not report progress.
        /// </summary>
        public IISManager()
        {
        }

        /// <summary>
        /// Creates a manager that reports the progress of its operations to <paramref name="progressHandler"/>.
        /// </summary>
        public IISManager(IProgress<string>? progressHandler)
        {
            _progressHandler = progressHandler;
        }

        /// <summary>
        /// Stops the IIS service (W3SVC) if it is running and waits up to 30 seconds for it to stop.
        /// </summary>
        public void Stop()
        {
            _progressHandler?.Report("Stopping IIS...");

            var service = new ServiceController("W3SVC");

            if (service.Status == ServiceControllerStatus.Running)
            {
                service.Stop();
                service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
            }

            _progressHandler?.Report("IIS stopped.");
        }

        /// <summary>
        /// Starts the IIS service (W3SVC) if it is stopped and waits up to 30 seconds for it to run.
        /// </summary>
        public void Start()
        {
            _progressHandler?.Report("Starting IIS...");

            var service = new ServiceController("W3SVC");
            if (service.Status == ServiceControllerStatus.Stopped)
            {
                service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
            }

            _progressHandler?.Report("IIS started.");
        }

        /// <summary>
        /// Lists the Acumatica instances hosted in IIS, one per distinct physical path. The root application, applications whose parent folder does not exist
        /// and applications whose parent folder contains the Pure solution are skipped.
        /// </summary>
        public IEnumerable<IISApp> GetAllApps()
        {
            var result = new List<IISApp>();
            using (ServerManager serverManager = new ServerManager())
            {
                foreach (var site in serverManager.Sites)
                {
                    foreach (var app in site.Applications)
                    {
                        if (app.Path == "/")
                        {
                            continue;
                        }

                        var path = app.VirtualDirectories.First().PhysicalPath;
                        var rootPath = new DirectoryInfo(path).Parent?.FullName ?? string.Empty;
                        if (!Directory.Exists(rootPath))
                        {
                            continue;
                        }

                        var rootContent = Directory.GetFiles(rootPath).Select(x => x.Split('\\').Last());
                        if (rootContent.Contains("Pure.sln") || rootContent.Contains("Pure"))
                        {
                            continue;
                        }

                        var instanceName = app.Path.NormalizePath();
                        result.Add(new IISApp
                        {
                            InstanceName = instanceName,
                            InstanceUrl = $"http://localhost/{instanceName}",
                            Path = path.NormalizePath(),
                            RootPath = rootPath.NormalizePath(),
                            AspTempFilesPath = Path.Combine(rootPath, TemporaryAspFiles, instanceName).NormalizePath(),
                            DatabaseName = string.Empty,
                            DatabaseConnectionString = string.Empty,
                            RegistryPath = string.Empty,
                            SnapshotPath = string.Empty,
                            CustomizationPath = string.Empty,
                            BackupPath = string.Empty,
                            Active = true,
                            InstalledOn = Directory.GetCreationTime(path),
                        });
                    }
                }
            }

            return result.GroupBy(app => app.Path).Select(g => g.First());
        }

        /// <summary>
        /// Gets the IIS applications that can be cleaned up, which are all the applications returned by <see cref="GetAllApps"/>.
        /// <paramref name="existingApps"/> is not used.
        /// </summary>
        public IEnumerable<IISApp> GetAppsInfo(IEnumerable<IISApp> existingApps)
        {
            return GetAllApps();
        }

        /// <summary>
        /// Removes the IIS applications of <paramref name="apps"/> from every site. IIS is stopped while the changes are made and started again afterwards.
        /// Does nothing unless IIS app cleanup is enabled in <paramref name="cleanupParameters"/>.
        /// </summary>
        public void Cleanup(IEnumerable<IISApp> apps, CleanupParameters cleanupParameters, CancellationToken cancellationToken = default)
        {
            if (!cleanupParameters.CleanupIISApps)
                return;

            cancellationToken.ThrowIfCancellationRequested();
            Stop();

            using (ServerManager serverManager = new ServerManager())
            {
                foreach (var site in serverManager.Sites)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var appsToRemove = FindAppsToRemove(site, apps);
                    int i = 1;
                    foreach (var app in appsToRemove)
                    {
                        _progressHandler?.Report($"Removing IIS entry {i++}/{appsToRemove.Count}: {app.Path}");
                        site.Applications.Remove(app);
                        _progressHandler?.Report($"Successfully removed IIS entry: {app.Path}");
                    }

                    serverManager.CommitChanges();
                }
            }

            Start();
        }

        /// <summary>
        /// Finds the applications of the site whose normalized path equals the instance name of one of <paramref name="iisApps"/>. Apps without an instance name are ignored.
        /// </summary>
        public List<Application> FindAppsToRemove(Site site, IEnumerable<IISApp> iisApps)
        {
            var appsToRemove = new List<Microsoft.Web.Administration.Application>();
            var appInstances = iisApps.Where(app => !string.IsNullOrEmpty(app.InstanceName)).Select(app => app.InstanceName);
            foreach (var appInstance in appInstances)
            {
                foreach (var app in site.Applications)
                {
                    if (!string.IsNullOrEmpty(appInstance))
                    {
                        if (app.Path.NormalizePath() == appInstance)
                        {
                            appsToRemove.Add(app);
                        }
                    }
                }
            }

            return appsToRemove;
        }

        /// <summary>
        /// Opens the URL in the default browser. A failure is reported to the progress handler instead of being thrown.
        /// </summary>
        public void OpenInBrowser(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                _progressHandler?.Report($"Failed to open URL {url} in browser: {ex.Message}");

            }
        }
    }
}
