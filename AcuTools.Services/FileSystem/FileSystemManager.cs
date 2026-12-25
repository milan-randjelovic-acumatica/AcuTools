using AcuTools.Services.Common;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

namespace AcuTools.Services.FileSystem
{
    public class FileSystemManager : ICleanupService
    {
        private const string TemporaryAspFiles = "TemporaryAspFiles";
        private const string Snapshots = "Snapshots";
        private const string Customization = "Customization";
        private const string BackUp = "BackUp";
        private const string Sites = "Sites";

        private readonly IProgress<string>? _progressHandler;

        public FileSystemManager()
        {
        }

        public FileSystemManager(IProgress<string> progressHandler)
        {
            _progressHandler = progressHandler;
        }

        public IEnumerable<IISApp> GetAllApps()
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// Lists the folders found under the root paths of <paramref name="existingApps"/> as cleanup candidates. A folder matching the instance name
        /// of an app in <paramref name="existingApps"/> updates and reuses that app; any other folder is returned as a new inactive app.
        /// </summary>
        public IEnumerable<IISApp> GetAppsInfo(IEnumerable<IISApp> existingApps)
        {
            var result = new Dictionary<string, IISApp>(StringComparer.OrdinalIgnoreCase);

            // Pre-populate dictionary with existing apps for O(1) lookups
            foreach (var app in existingApps)
            {
                if (!string.IsNullOrEmpty(app.InstanceName) && !result.ContainsKey(app.InstanceName))
                {
                    result[app.InstanceName] = app;
                }
            }

            foreach (var rootFolder in existingApps.Select(x => x.RootPath).Distinct().ToList())
            {
                var normalizedRootFolder = rootFolder.NormalizePath();
                var paths = Directory.GetDirectories(rootFolder).ExcludeStandardFolders();

                foreach (var path in paths)
                {
                    string folderName = Path.GetFileName(path).NormalizePath();
                    if (string.IsNullOrEmpty(folderName))
                    {
                        continue;
                    }

                    if (folderName == TemporaryAspFiles)
                    {
                        ProcessSpecialFolder(path, result, (app, normalizedPath) => app.AspTempFilesPath = normalizedPath);
                    }
                    else if (folderName == Snapshots)
                    {
                        ProcessSpecialFolder(path, result, (app, normalizedPath) => app.SnapshotPath = normalizedPath);
                    }
                    else if (folderName == Customization)
                    {
                        ProcessSpecialFolder(path, result, (app, normalizedPath) => app.CustomizationPath = normalizedPath);
                    }
                    else if (folderName == BackUp)
                    {
                        ProcessSpecialFolder(Path.Combine(path, Sites), result, (app, normalizedPath) => app.BackupPath = normalizedPath);
                    }
                    else
                    {
                        var normalizedPath = path.NormalizePath();

                        if (result.TryGetValue(folderName, out var existingApp))
                        {
                            existingApp.InstanceName = existingApp.InstanceName != string.Empty ? existingApp.InstanceName : folderName;
                            existingApp.Path = normalizedPath;
                            if (existingApp.InstalledOn == DateTime.MinValue)
                            {
                                existingApp.InstalledOn = Directory.GetCreationTime(path);
                            }
                        }
                        else
                        {
                            result[folderName] = new IISApp
                            {
                                InstanceName = folderName,
                                DatabaseName = string.Empty,
                                DatabaseConnectionString = string.Empty,
                                Path = normalizedPath,
                                RootPath = normalizedRootFolder,
                                AspTempFilesPath = string.Empty,
                                CustomizationPath = string.Empty,
                                BackupPath = string.Empty,
                                SnapshotPath = string.Empty,
                                RegistryPath = string.Empty,
                                Active = false,
                                InstalledOn = Directory.GetCreationTime(path),
                            };
                        }
                    }
                }
            }

            return result.Values;
        }

        private void ProcessSpecialFolder(string path, Dictionary<string, IISApp> result, Action<IISApp, string> setPathAction)
        {
            var normalizedPath = path.NormalizePath();
            var subPaths = Directory.GetDirectories(path).ExcludeStandardFolders();

            foreach (var subPath in subPaths)
            {
                string instanceName = Path.GetFileName(subPath).NormalizePath();
                if (string.IsNullOrEmpty(instanceName))
                {
                    continue;
                }

                var normalizedSubPath = subPath.NormalizePath();

                if (result.TryGetValue(instanceName, out var existingApp))
                {
                    existingApp.InstanceName = existingApp.InstanceName != string.Empty ? existingApp.InstanceName : instanceName;
                    setPathAction(existingApp, normalizedSubPath);
                    if (existingApp.InstalledOn == DateTime.MinValue)
                    {
                        existingApp.InstalledOn = Directory.GetCreationTime(subPath);
                    }
                }
                else
                {
                    var newApp = new IISApp
                    {
                        InstanceName = instanceName,
                        DatabaseName = string.Empty,
                        DatabaseConnectionString = string.Empty,
                        Path = string.Empty,
                        RootPath = normalizedPath,
                        AspTempFilesPath = string.Empty,
                        SnapshotPath = string.Empty,
                        CustomizationPath = string.Empty,
                        BackupPath = string.Empty,
                        RegistryPath = string.Empty,
                        Active = false,
                        InstalledOn = Directory.GetCreationTime(subPath),
                    };
                    setPathAction(newApp, normalizedSubPath);
                    result[instanceName] = newApp;
                }
            }
        }

        /// <summary>
        /// Deletes the folders of <paramref name="apps"/> for each folder type that is enabled in <paramref name="cleanupParameters"/>.
        /// </summary>
        public void Cleanup(IEnumerable<IISApp> apps, CleanupParameters cleanupParameters, CancellationToken cancellationToken = default)
        {
            if (cleanupParameters.CleanupFiles)
            {
                CleanupAppFolders(apps, cancellationToken);
            }

            if (cleanupParameters.CleanupAspTemp)
            {
                CleanupAspTempFolders(apps, cancellationToken);
            }

            if (cleanupParameters.CleanupSnapshots)
            {
                CleanupSnapshotFolders(apps, cancellationToken);
            }

            if (cleanupParameters.CleanupCustomizations)
            {
                CleanupCustomizationFolders(apps, cancellationToken);
            }

            if (cleanupParameters.CleanupBackups)
            {
                CleanupBackupFolders(apps, cancellationToken);
            }
        }

        /// <summary>Deletes the application folder of every app in <paramref name="apps"/>.</summary>
        public void CleanupAppFolders(IEnumerable<IISApp> apps, CancellationToken cancellationToken = default)
        {
            int i = 1;
            foreach (var app in apps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(app.Path) && Directory.Exists(app.Path))
                {
                    _progressHandler?.Report($"Cleaning folders {i++}/{apps.Count()}: {app.Path}");
                    PrepareDirectoryForDeletion(app.Path);
                    Directory.Delete(app.Path, true);
                    _progressHandler?.Report($"Successfully deleted folder: {app.Path}");
                }
            }
        }

        /// <summary>Deletes the ASP.NET temporary files folder of every app in <paramref name="apps"/>.</summary>
        public void CleanupAspTempFolders(IEnumerable<IISApp> apps, CancellationToken cancellationToken = default)
        {
            int i = 1;
            foreach (var app in apps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(app.AspTempFilesPath) && Directory.Exists(app.AspTempFilesPath))
                {
                    _progressHandler?.Report($"Deleting ASP temp files: {i++}/{apps.Count()} {app.AspTempFilesPath}");
                    PrepareDirectoryForDeletion(app.AspTempFilesPath);
                    Directory.Delete(app.AspTempFilesPath, true);
                    _progressHandler?.Report($"Successfully deleted ASP temp files: {app.AspTempFilesPath}");
                }
            }
        }

        /// <summary>Deletes the snapshot folder of every app in <paramref name="apps"/>.</summary>
        public void CleanupSnapshotFolders(IEnumerable<IISApp> apps, CancellationToken cancellationToken = default)
        {
            int i = 1;
            foreach (var app in apps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(app.SnapshotPath) && Directory.Exists(app.SnapshotPath))
                {
                    _progressHandler?.Report($"Deleting snapshot files: {i++}/{apps.Count()} {app.SnapshotPath}");
                    PrepareDirectoryForDeletion(app.SnapshotPath);
                    Directory.Delete(app.SnapshotPath, true);
                    _progressHandler?.Report($"Successfully deleted snapshot files: {app.SnapshotPath}");
                }
            }
        }

        /// <summary>Deletes the customization folder of every app in <paramref name="apps"/>.</summary>
        public void CleanupCustomizationFolders(IEnumerable<IISApp> apps, CancellationToken cancellationToken = default)
        {
            int i = 1;
            foreach (var app in apps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(app.CustomizationPath) && Directory.Exists(app.CustomizationPath))
                {
                    _progressHandler?.Report($"Deleting customization files: {i++}/{apps.Count()} {app.CustomizationPath}");
                    PrepareDirectoryForDeletion(app.CustomizationPath);
                    Directory.Delete(app.CustomizationPath, true);
                    _progressHandler?.Report($"Successfully deleted customization files: {app.CustomizationPath}");
                }
            }
        }

        /// <summary>Deletes the backup folder of every app in <paramref name="apps"/>.</summary>
        public void CleanupBackupFolders(IEnumerable<IISApp> apps, CancellationToken cancellationToken = default)
        {
            int i = 1;
            foreach (var app in apps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(app.BackupPath) && Directory.Exists(app.BackupPath))
                {
                    _progressHandler?.Report($"Deleting backup files: {i++}/{apps.Count()} {app.BackupPath}");
                    PrepareDirectoryForDeletion(app.BackupPath);
                    Directory.Delete(app.BackupPath, true);
                    _progressHandler?.Report($"Successfully deleted backup files: {app.BackupPath}");
                }
            }
        }

        public void PrepareDirectoryForDeletion(string path)
        {
            GrantFullControl(path);
            File.SetAttributes(path, FileAttributes.Normal);

            foreach (var directory in Directory.GetDirectories(path, "*", SearchOption.AllDirectories))
            {
                GrantFullControl(directory);
                File.SetAttributes(directory, FileAttributes.Normal);
            }

            foreach (var file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                GrantFullControl(file);
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "<Pending>")]
        public void GrantFullControl(string path)
        {
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var rule = new FileSystemAccessRule(
                admins,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow);

            if (Directory.Exists(path))
            {
                var dirInfo = new DirectoryInfo(path);
                var security = dirInfo.GetAccessControl();
                security.AddAccessRule(rule);
                dirInfo.SetAccessControl(security);
                return;
            }

            if (File.Exists(path))
            {
                var fileInfo = new FileInfo(path);
                var security = fileInfo.GetAccessControl();
                security.AddAccessRule(new FileSystemAccessRule(
                    admins,
                    FileSystemRights.FullControl,
                    AccessControlType.Allow));
                fileInfo.SetAccessControl(security);
            }
        }

        public void OpenInExplorer(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
                }
                else if (File.Exists(path))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                }
                else
                {
                    _progressHandler?.Report($"Path not found: {path}");
                }
            }
            catch (Exception ex)
            {
                _progressHandler?.Report($"Error opening path: {ex.Message}");
            }
        }
    }
}
