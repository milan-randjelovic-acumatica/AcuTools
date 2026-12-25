using AcuTools.Services.Common;
using Microsoft.Data.SqlClient;

namespace AcuTools.Services.FileSystem
{
    public class WebConfigManager : IUtilityService
    {
        private readonly IProgress<string>? _progressHandler;

        public WebConfigManager()
        {

        }

        public WebConfigManager(IProgress<string> progressHandler)
        {
            _progressHandler = progressHandler;
        }
        
        /// <summary>
        /// Returns the apps of <paramref name="existingApps"/> that have a web.config. The database name and the server connection string
        /// (without the database) are read from the web.config connection string and stored in the app; an unreadable connection string leaves the app unchanged.
        /// </summary>
        public IEnumerable<IISApp> GetAppsInfo(IEnumerable<IISApp> existingApps)
        {
            var result = new List<IISApp>();

            foreach (var app in existingApps)
            {
                if (!string.IsNullOrEmpty(app.Path) && Directory.Exists(app.Path))
                {
                    var webConfigFilePath = Path.Combine(app.Path, Constants.WebConfig);
                    if (File.Exists(webConfigFilePath))
                    {
                        var connectionString = ReadConnectionString(webConfigFilePath);
                        if (connectionString != null && !string.IsNullOrEmpty(connectionString.InitialCatalog))
                        {
                            app.DatabaseName = connectionString.InitialCatalog ?? app.DatabaseName ?? string.Empty;

                            // The database is appended when connecting, so the stored connection string must not contain it.
                            connectionString.Remove("Initial Catalog");
                            app.DatabaseConnectionString = connectionString.ConnectionString ?? app.DatabaseConnectionString ?? string.Empty;
                        }

                        result.Add(app);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Reads the connection string named ProjectX, or the first one when there is no such name, from the web.config.
        /// Returns null when the file has no usable connection string.
        /// </summary>
        private SqlConnectionStringBuilder? ReadConnectionString(string webConfigFilePath)
        {
            try
            {
                var doc = new System.Xml.XmlDocument();
                doc.Load(webConfigFilePath);

                var entry = doc.SelectSingleNode("//connectionStrings/add[@name='ProjectX']")
                    ?? doc.SelectSingleNode("//connectionStrings/add[@connectionString]");
                var value = entry?.Attributes?["connectionString"]?.Value;

                return string.IsNullOrWhiteSpace(value) ? null : new SqlConnectionStringBuilder(value);
            }
            catch (Exception ex) when (ex is System.Xml.XmlException || ex is ArgumentException || ex is IOException)
            {
                _progressHandler?.Report($"Could not read the connection string from: {webConfigFilePath}");
                return null;
            }
        }

        /// <summary>Sets EnableLegacyUI to true in the web.config of every app in <paramref name="apps"/>.</summary>
        public void EnableLegacyUI(IEnumerable<IISApp> apps)
        {
            int i = 1;
            foreach (var app in apps)
            {
                if (!string.IsNullOrEmpty(app.Path) && Directory.Exists(app.Path))
                {
                    var webConfigFilePath = Path.Combine(app.Path, Constants.WebConfig);
                    if (File.Exists(webConfigFilePath))
                    {
                        _progressHandler?.Report($"Enabling Legacy UI {i++}/{apps.Count()} for: {app.InstanceName}");

                        var doc = new System.Xml.XmlDocument();
                        doc.Load(webConfigFilePath);

                        var appSettings = doc.SelectSingleNode("//appSettings");
                        if (appSettings != null)
                        {
                            // Update existing key if present, otherwise add it
                            var existing = appSettings.SelectSingleNode("add[@key='EnableLegacyUI']");
                            if (existing != null)
                            {
                                existing.Attributes!["value"]!.Value = "true";
                            }
                            else
                            {
                                var entry = doc.CreateElement("add");
                                entry.SetAttribute("key", "EnableLegacyUI");
                                entry.SetAttribute("value", "true");
                                appSettings.AppendChild(entry);
                            }

                            doc.Save(webConfigFilePath);
                            _progressHandler?.Report($"Successfully enabled Legacy UI for: {app.InstanceName}");
                        }
                    }
                }
            }
        }

        /// <summary>Sets EnableSiteMapSwitchUI to true in the web.config of every app in <paramref name="apps"/>.</summary>
        public void EnableModernUISwitch(IEnumerable<IISApp> apps)
        {
            int i = 1;
            foreach (var app in apps)
            {
                if (!string.IsNullOrEmpty(app.Path) && Directory.Exists(app.Path))
                {
                    var webConfigFilePath = Path.Combine(app.Path, Constants.WebConfig);
                    if (File.Exists(webConfigFilePath))
                    {
                        _progressHandler?.Report($"Enabling Modern UI switch {i++}/{apps.Count()} for: {app.InstanceName}");

                        var doc = new System.Xml.XmlDocument();
                        doc.Load(webConfigFilePath);

                        var appSettings = doc.SelectSingleNode("//appSettings");
                        if (appSettings != null)
                        {
                            // Update existing key if present, otherwise add it
                            var existing = appSettings.SelectSingleNode("add[@key='EnableSiteMapSwitchUI']");
                            if (existing != null)
                            {
                                existing.Attributes!["value"]!.Value = "true";
                            }
                            else
                            {
                                var entry = doc.CreateElement("add");
                                entry.SetAttribute("key", "EnableSiteMapSwitchUI");
                                entry.SetAttribute("value", "true");
                                appSettings.AppendChild(entry);
                            }

                            doc.Save(webConfigFilePath);
                            _progressHandler?.Report($"Successfully enabled Modern UI switch for: {app.InstanceName}");
                        }
                    }
                }
            }
        }

        /// <summary>Sets the session timeout to <paramref name="newTimeoutInMinutes"/> in the web.config of every app in <paramref name="apps"/>.</summary>
        public void ExtendSessionTimeout(IEnumerable<IISApp> apps, int newTimeoutInMinutes = 24 * 60)
        {
            int i = 1;
            foreach (var app in apps)
            {
                if (!string.IsNullOrEmpty(app.Path) && Directory.Exists(app.Path))
                {
                    var webConfigFilePath = Path.Combine(app.Path, Constants.WebConfig);
                    if (File.Exists(webConfigFilePath))
                    {
                        _progressHandler?.Report($"Extending session timeout {i++}/{apps.Count()} for: {app.InstanceName}");
                        var doc = new System.Xml.XmlDocument();
                        doc.Load(webConfigFilePath);
                        var sessionStateNode = doc.SelectSingleNode("//sessionState");
                        if (sessionStateNode != null)
                        {
                            sessionStateNode.Attributes!["timeout"]!.Value = newTimeoutInMinutes.ToString();
                            doc.Save(webConfigFilePath);
                            _progressHandler?.Report($"Successfully extended session timeout for: {app.InstanceName}");
                        }
                    }
                }
            }
        }
    }
}
