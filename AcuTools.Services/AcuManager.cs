using AcuTools.Models;
using AcuTools.Services.Azure;
using AcuTools.Services.Common;
using AcuTools.Services.IIS;

namespace AcuTools.Services
{
    public class AcuManager : IAppsCollection
    {
        private IEnumerable<ICleanupService> _cleanupServices { get; set; }
        private IEnumerable<IISApp> _apps = new List<IISApp>();
        public CleanupParameters CleanupParameters { get; set; } = new CleanupParameters();
        public FilterParameters FilterParameters { get; set; } = new FilterParameters();

        /// <summary>
        /// Creates a manager that scans and cleans up with <paramref name="cleanupServices"/>, in the given order.
        /// </summary>
        public AcuManager(IEnumerable<ICleanupService> cleanupServices)
        {
            _cleanupServices = cleanupServices.ToList();
        }

        public IAppsCollection GetAllInstances()
        {
            // The scan must not touch CleanupParameters: a scan overlapping a pending or running cleanup would
            // otherwise add every discovered database and registry entry to the apps that get deleted.
            var scanParameters = new CleanupParameters();

            foreach (var cleanupService in _cleanupServices)
            {
                var appsForCleanup = cleanupService?.GetAppsForCleanup(scanParameters) ?? Enumerable.Empty<IISApp>();
                if (appsForCleanup.Any())
                {
                    scanParameters.Apps = scanParameters.Apps
                        .Concat(appsForCleanup)
                        .GroupBy(x => x.InstanceName)
                        .Select(g => g.First())
                        .ToList();
                }
            }

            _apps = scanParameters.Apps;

            return this;
        }

        public IAppsCollection Filter()
        {
            var apps = _apps
                .Where(x => (FilterParameters.ShowActiveApps && x.Active) || (FilterParameters.ShowJunk && !x.Active))
                .Where(x => x.InstalledOn.Date <= FilterParameters.CutoffDate);

            var result = new List<IISApp>();
            foreach (var app in apps)
            {
                if (
                    FilterParameters.ShowDatabases && !string.IsNullOrEmpty(app.DatabaseName) ||
                    FilterParameters.ShowFiles && !string.IsNullOrEmpty(app.Path) ||
                    FilterParameters.ShowAspTempFiles && !string.IsNullOrEmpty(app.AspTempFilesPath) ||
                    FilterParameters.ShowSnapshots && !string.IsNullOrEmpty(app.SnapshotPath) ||
                    FilterParameters.ShowCustomizations && !string.IsNullOrEmpty(app.CustomizationPath) ||
                    FilterParameters.ShowBackups && !string.IsNullOrEmpty(app.BackupPath) ||
                    FilterParameters.ShowRegistry && !string.IsNullOrEmpty(app.RegistryPath))
                {
                    result.Add(app);
                }
            }

            _apps = result;

            return this;
        }

        public IAppsCollection OrderBy(Func<IISApp, object> keySelector)
        {
            _apps = _apps.OrderBy(keySelector);
            return this;
        }

        public IAppsCollection AddRowNumbers()
        {
            for (int i = 0; i < _apps.Count(); i++)
            {
                _apps.ElementAt(i).Id = i + 1;
            }

            return this;
        }

        public List<IISApp> ToList()
        {
            return _apps.ToList();
        }

        public void Cleanup(CancellationToken cancellationToken = default)
        {
            // Every service must work on the same parameters, even if CleanupParameters is replaced mid-cleanup.
            var parameters = CleanupParameters;
            var iisService = _cleanupServices.OfType<IISManager>().FirstOrDefault();

            iisService?.Stop();

            try
            {
                foreach (var cleanupService in _cleanupServices)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    cleanupService?.Cleanup(parameters, cancellationToken);
                }
            }
            finally
            {
                iisService?.Start();
            }
        }
    }
}
