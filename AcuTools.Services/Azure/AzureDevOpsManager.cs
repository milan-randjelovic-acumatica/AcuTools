using AcuTools.Services.FileSystem;
using AcuTools.Services.Http;
using Azure.Core;
using Azure.Identity;
using Microsoft.TeamFoundation.Build.WebApi;
using Microsoft.TeamFoundation.Core.WebApi;
using Microsoft.TeamFoundation.SourceControl.WebApi;
using Microsoft.VisualStudio.Services.Client;
using Microsoft.VisualStudio.Services.WebApi;
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Web;

namespace AcuTools.Services.Azure
{
    public class AzureDevOpsManager
    {
        private readonly IProgress<string>? _progressHandler;
        private AzureCliCredential? _azureCliCredential;
        private readonly AzureCliInstaller _azureCliInstaller;

        /// <summary>
        /// Asked before Azure CLI is installed; returning false cancels the operation.
        /// </summary>
        public Func<bool>? ConfirmCliInstall { get; set; }
        public AzureDevOpsParameters AzureDevOpsParameters { get; set; } = new AzureDevOpsParameters();


        public AzureDevOpsManager(IProgress<string> progressHandler)
        {
            _progressHandler = progressHandler;
            _azureCliInstaller = new AzureCliInstaller(_progressHandler);
        }

        /// <summary>
        /// Makes sure Azure CLI is installed, installing it after <see cref="ConfirmCliInstall"/> approves.
        /// </summary>
        public Task EnsureAzureCliInstalledAsync(CancellationToken cancellationToken = default)
            => _azureCliInstaller.EnsureInstalledAsync(_progressHandler, ConfirmCliInstall, cancellationToken);

        /// <summary>
        /// Makes sure Azure CLI is installed and can issue a token for Azure DevOps, signing in when it cannot.
        /// </summary>
        public async Task EnsureAzureCliAuthenticatedAsync(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            await EnsureAzureCliInstalledAsync(cancellationToken);

            _azureCliCredential ??= new AzureCliCredential();
            var request = new TokenRequestContext(new[] { parameters.AzureDevOpsScope });
            try
            {
                await _azureCliCredential.GetTokenAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is CredentialUnavailableException || ex is AuthenticationFailedException)
            {
                await _azureCliInstaller.LoginAsync(cancellationToken);
                _azureCliCredential = new AzureCliCredential();
                await _azureCliCredential.GetTokenAsync(request, cancellationToken);
            }
        }

        private async Task<AccessToken> GetAccessToken(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            AccessToken result = default;

            try
            {
                await EnsureAzureCliAuthenticatedAsync(parameters, cancellationToken);

                result = await _azureCliCredential!.GetTokenAsync(new TokenRequestContext(new[] { parameters.AzureDevOpsScope }), cancellationToken);
            }
            catch (Exception ex)
            {
                _progressHandler?.Report($"Failed to get access token: {ex.Message}");
                throw;
            }

            return result;
        }

        private async Task<T> GetClientAsync<T>(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
            where T : IVssHttpClient
        {
            T result;

            try
            {
                var token = await GetAccessToken(parameters, cancellationToken);

                var connection = new VssConnection(
                  new Uri(parameters.OrganizationUrl),
                  new VssAadCredential(new VssAadToken("Bearer", token.Token)),
                  new VssClientHttpRequestSettings()
                  {
                      SendTimeout = TimeSpan.FromMinutes(30),
                  });

                result = connection.GetClient<T>();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _progressHandler?.Report($"Failed to create http client: {ex.Message}");
                throw;
            }

            return result;
        }

        /// <summary>
        /// Lists the builds of the packaging build definition for the configured branch.
        /// </summary>
        public async Task<List<Build>> GetBuildsAsync(AzureDevOpsParameters parameters)
        {
            var buildClient = await GetClientAsync<BuildHttpClient>(parameters);

            var builds = await buildClient.GetBuildsAsync(parameters.ProjectName,
                definitions: new List<int> { parameters.FlexPackagingDefinitionId },
                branchName: parameters.BranchName);

            return builds;
        }

        /// <summary>
        /// Lists all projects of the organization.
        /// </summary>
        public async Task<List<string>> GetProjectsAsync(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            try
            {
                var projectClient = await GetClientAsync<ProjectHttpClient>(parameters, cancellationToken);
                var projects = await projectClient.GetProjects(ProjectState.WellFormed);
                return projects
                    .Select(p => p.Name)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _progressHandler?.Report($"Failed to list projects: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Lists all build definitions of the project.
        /// </summary>
        public async Task<List<AzureDevOpsDefinition>> GetDefinitionsAsync(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            try
            {
                var buildClient = await GetClientAsync<BuildHttpClient>(parameters, cancellationToken);
                var references = await buildClient.GetDefinitionsAsync(parameters.ProjectName, cancellationToken: cancellationToken);

                return references
                    .Select(d => new AzureDevOpsDefinition(d.Id, d.Name))
                    .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _progressHandler?.Report($"Failed to list definitions: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Lists all branches of the repository used by the packaging build definition.
        /// </summary>
        public async Task<List<string>> GetBranchesAsync(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            try
            {
                var buildClient = await GetClientAsync<BuildHttpClient>(parameters, cancellationToken);
                var gitClient = await GetClientAsync<GitHttpClient>(parameters, cancellationToken);

                var definition = await buildClient.GetDefinitionAsync(parameters.ProjectName, parameters.FlexPackagingDefinitionId, cancellationToken: cancellationToken);
                if (!Guid.TryParse(definition?.Repository?.Id, out var repositoryId))
                {
                    throw new InvalidOperationException("The build definition is not linked to an Azure Repos Git repository.");
                }

                var refs = await gitClient.GetRefsAsync(repositoryId, filter: "heads/", cancellationToken: cancellationToken);

                return refs
                    .Select(r => r.Name)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _progressHandler?.Report($"Failed to list branches: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Downloads the artifact of the build to the output folder as a zip file and validates it. A corrupted or canceled download is removed.
        /// </summary>
        public async Task<PackageDownloadResult> DownloadPackageAsync(AzureDevOpsParameters parameters, Build build, CancellationToken cancellationToken = default)
        {
            string? outputFilePath = null;

            try
            {
                var token = await GetAccessToken(parameters, cancellationToken);
                var buildClient = await GetClientAsync<BuildHttpClient>(parameters, cancellationToken);

                // GetArtifactContentZipAsync answers with a 302 redirect that the VSS client reports as an error,
                // so download from the artifact's DownloadUrl with a regular HttpClient (which follows redirects).
                var artifact = await buildClient.GetArtifactAsync(parameters.ProjectName, build.Id, parameters.ArtifactName, cancellationToken: cancellationToken);
                var downloadUrl = artifact?.Resource?.DownloadUrl;
                if (string.IsNullOrEmpty(downloadUrl))
                {
                    throw new InvalidOperationException($"Artifact '{parameters.ArtifactName}' has no download URL.");
                }

                outputFilePath = FileSystemUtils.GetZipFilePath(parameters.OutputFilePath, build.BuildNumber);

                using (var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

                    using (var response = await SharedHttpClient.SendAsync(SharedHttpClient.Default, request, TimeSpan.FromMinutes(30), cancellationToken))
                    {
                        response.EnsureSuccessStatusCode();

                        var totalBytes = response.Content.Headers.ContentLength;

                        using (var artifactStream = await response.Content.ReadAsStreamAsync())
                        using (var fileStream = new FileStream(outputFilePath, FileMode.Create, FileAccess.Write))
                        {
                            var buffer = new byte[81920];
                            long receivedBytes = 0;
                            var lastReported = -1;
                            int read;
                            while ((read = await artifactStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
                            {
                                await fileStream.WriteAsync(buffer, 0, read, cancellationToken);
                                receivedBytes += read;

                                var receivedMb = receivedBytes / 1048576.0;
                                if (totalBytes is > 0)
                                {
                                    var percent = (int)(receivedBytes * 100 / totalBytes.Value);
                                    if (percent == lastReported)
                                        continue;

                                    lastReported = percent;
                                    _progressHandler?.Report($"Downloading package {build.BuildNumber}: {receivedMb:F1} / {totalBytes.Value / 1048576.0:F1} MB ({percent}%)");
                                }
                                else if ((int)receivedMb != lastReported)
                                {
                                    // The server did not announce a size, so only the downloaded amount can be shown.
                                    lastReported = (int)receivedMb;
                                    _progressHandler?.Report($"Downloading package {build.BuildNumber}: {receivedMb:F1} MB");
                                }
                            }
                        }
                    }
                }

                _progressHandler?.Report("Validating the downloaded package...");
                var validationError = await FileSystemUtils.ValidateZipAsync(outputFilePath, cancellationToken);
                if (validationError != null)
                {
                    await FileSystemUtils.DeleteFileAsync(outputFilePath);
                    _progressHandler?.Report($"The downloaded package is corrupted and was removed: {validationError}");
                    return PackageDownloadResult.Corrupted;
                }

                _progressHandler?.Report($"Package downloaded successfully to {outputFilePath}");
                return PackageDownloadResult.Succeeded;
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                await FileSystemUtils.DeleteFileAsync(outputFilePath);
                _progressHandler?.Report("Download canceled.");
                return PackageDownloadResult.Canceled;
            }
            catch (Exception exception)
            {
                _progressHandler?.Report($"Failed to download package: {exception.Message}");
                return PackageDownloadResult.Failed;
            }
        }

        /// <summary>
        /// Deletes the downloaded package of the build together with the folder it was extracted to. Returns false when the removal throws an I/O or access error.
        /// </summary>
        public async Task<bool> RemovePackageAsync(AzureDevOpsParameters parameters, Build build)
        {
            try
            {
                var packageFilePath = FileSystemUtils.GetZipFilePath(parameters.OutputFilePath, build.BuildNumber);
                
                _progressHandler?.Report($"Removing package: {packageFilePath}");
                await FileSystemUtils.DeleteFileAsync(packageFilePath);
                _progressHandler?.Report($"Package removed: {packageFilePath}");

                var extractPath = FileSystemUtils.GetExtractedFolderPath(parameters.OutputFilePath, build.BuildNumber);
                _progressHandler?.Report($"Removing extracted folder: {extractPath}");
                await FileSystemUtils.DeleteDirectoryAsync(extractPath);
                _progressHandler?.Report($"Extracted folder removed: {extractPath}");


                _progressHandler?.Report($"Package removed: {packageFilePath}");
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _progressHandler?.Report($"Failed to remove package: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Starts the installer of the downloaded package. The package is extracted to a folder named after it next to the zip file,
        /// unless <paramref name="reuseExtracted"/> is set and that folder already contains an installer, in which case it is used as is.
        /// The installer is not waited for; it is started through the shell so that it can ask for elevation.
        /// </summary>
        public async Task<PackageInstallResult> InstallPackageAsync(AzureDevOpsParameters parameters, Build build, bool reuseExtracted = false, CancellationToken cancellationToken = default)
        {
            try
            {
                string packageFilePath = FileSystemUtils.GetZipFilePath(parameters.OutputFilePath, build.BuildNumber);
                var extractPath = FileSystemUtils.GetExtractedFolderPath(parameters.OutputFilePath, build.BuildNumber);

                var installerPath = reuseExtracted && Directory.Exists(extractPath) ? FileSystemUtils.GetInstallerFilePath(extractPath) : null;
                if (installerPath == null)
                {
                    _progressHandler?.Report($"Extracting the package {build.BuildNumber}...");
                    var extractResult = await ExtractPackageAsync(parameters, build, cancellationToken);
                    switch (extractResult)
                    {
                        case PackageExtractResult.Canceled:
                            _progressHandler?.Report("Installation canceled.");
                            return PackageInstallResult.Canceled;
                        case PackageExtractResult.Corrupted:
                        case PackageExtractResult.Failed:
                            return PackageInstallResult.Failed;
                    }

                    installerPath = FileSystemUtils.GetInstallerFilePath(extractPath);
                }

                if (installerPath == null)
                {
                    _progressHandler?.Report($"Installer not found for package {build.BuildNumber}.");
                    return PackageInstallResult.InstallerNotFound;
                }

                _progressHandler?.Report($"Installer started for package {build.BuildNumber}.");

                System.Diagnostics.Process.Start(new ProcessStartInfo(installerPath)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(installerPath)!,
                });

                return PackageInstallResult.Started;
            }
            catch (OperationCanceledException)
            {
                _progressHandler?.Report("Installation canceled.");
                return PackageInstallResult.Canceled;
            }
            catch (Exception exception)
            {
                _progressHandler?.Report($"Failed to install package {build.BuildNumber}: {exception.Message}");
                return PackageInstallResult.Failed;
            }
        }

        /// <summary>
        /// Extracts the downloaded package of the build into the folder named after it next to the zip file, replacing any previous content.
        /// A partially extracted folder is removed when the extraction is canceled or fails.
        /// </summary>
        public async Task<PackageExtractResult> ExtractPackageAsync(AzureDevOpsParameters parameters, Build build, CancellationToken cancellationToken)
        {
            string packageFilePath = FileSystemUtils.GetZipFilePath(parameters.OutputFilePath, build.BuildNumber);
            var extractPath = FileSystemUtils.GetExtractedFolderPath(parameters.OutputFilePath, build.BuildNumber);

            try
            {
                await Task.Run(async () =>
                {
                   
                    cancellationToken.ThrowIfCancellationRequested();
                    await FileSystemUtils.DeleteDirectoryAsync(extractPath);

                    ZipFile.ExtractToDirectory(packageFilePath, extractPath);
                }, cancellationToken);

                _progressHandler?.Report($"Package extracted to {extractPath}");
                return PackageExtractResult.Succeeded;
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                await FileSystemUtils.DeleteDirectoryAsync(extractPath);
                _progressHandler?.Report("Extraction canceled.");
                return PackageExtractResult.Canceled;
            }
            catch (InvalidDataException exception)
            {
                await FileSystemUtils.DeleteDirectoryAsync(extractPath);
                _progressHandler?.Report($"The package is corrupted and cannot be extracted: {exception.Message}");
                return PackageExtractResult.Corrupted;
            }
            catch (Exception exception)
            {
                await FileSystemUtils.DeleteDirectoryAsync(extractPath);
                _progressHandler?.Report($"Failed to extract package: {exception.Message}");
                return PackageExtractResult.Failed;
            }
        }
    }
}
