using System.IO.Compression;

namespace AcuTools.Services.FileSystem
{
    public class FileSystemUtils
    {
        /// <summary>
        /// Gets the path of the package zip file for the build inside <paramref name="filePath"/>. Characters that are invalid in a file name are replaced with '_'.
        /// </summary>
        public static string GetZipFilePath(string filePath, string buildNumber)
        {
            var fileName = string.Concat(buildNumber.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            return Path.Combine(filePath, $"{fileName}.zip");
        }

        /// <summary>
        /// Gets the path of the folder the package of the build is extracted to, which is the zip file path without the extension.
        /// </summary>
        public static string GetExtractedFolderPath(string filePath, string buildNumber)
        {
            var zipFilePath = GetZipFilePath(filePath, buildNumber);
            return zipFilePath.Replace(".zip", "");
        }

        /// <summary>
        /// Gets the path of the installer (ac.exe) inside the extracted package <paramref name="folder"/>. The file is not checked for existence.
        /// </summary>
        public static string GetInstallerFilePath(string folder)
        {
            return Path.Combine(folder, "xRPFlex", "Acumatica ERP", "Data", "ac.exe");
        }

        /// <summary>
        /// Deletes the file if it exists. Returns false when the deletion failed; a missing file counts as success.
        /// </summary>
        public static async Task<bool> DeleteFileAsync(string? filePath)
        {
            try
            {
                await Task.Run(() =>
                {
                    if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                }).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Deletes the directory with all its content if it exists. Errors are ignored.
        /// </summary>
        public static async Task DeleteDirectoryAsync(string path)
        {
            try
            {
                await Task.Run(() =>
                {
                    if (Directory.Exists(path))
                    {
                        Directory.Delete(path, true);
                    }
                }).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Opens the archive and decompresses every entry. Returns null when the zip is valid, otherwise the reason it is not.
        /// </summary>
        public static async Task<string?> ValidateZipAsync(string path, CancellationToken cancellationToken)
        {
            try
            {
                using (var archive = ZipFile.OpenRead(path))
                {
                    if (archive.Entries.Count == 0)
                    {
                        return "the archive is empty.";
                    }

                    var buffer = new byte[81920];
                    foreach (var entry in archive.Entries)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        using (var entryStream = entry.Open())
                        {
                            long total = 0;
                            int read;
                            while ((read = await entryStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                total += read;
                            }

                            if (total != entry.Length)
                            {
                                return $"entry '{entry.FullName}' has an unexpected size.";
                            }
                        }
                    }
                }

                return null;
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is NotSupportedException)
            {
                return ex.Message;
            }
        }

        /// <summary>
        /// Checks whether the file starts with the "MZ" signature of a Windows executable (.exe or .dll). Only the signature is checked, not that the file is a valid executable.
        /// </summary>
        public static bool LooksLikeExecutable(string path)
        {
            using var stream = File.OpenRead(path);
            return stream.Length > 2 && stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
        }

        
        /// <summary>
        /// Gets default downloads folder
        /// </summary>
        /// <returns></returns>
        public static string GetDefaultDownloadFolder() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    }
}
