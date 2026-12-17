using System;
using System.Collections.Generic;
using System.Text;

namespace AcuTools.Services.Azure
{
    public enum PackageDownloadResult
    {
        Succeeded,
        Canceled,
        Failed,
        Corrupted,
    }

    public enum PackageExtractResult
    {
        Succeeded,
        Canceled,
        Failed,
        Corrupted,
    }

    public enum PackageInstallResult
    {
        Started,
        Canceled,
        InstallerNotFound,
        Failed,
    }
}
