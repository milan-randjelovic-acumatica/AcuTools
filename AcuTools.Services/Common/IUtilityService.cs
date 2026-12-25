namespace AcuTools.Services.Common
{
    public interface IUtilityService
    {
        /// <summary>
        /// Collects the additional information this service has about <paramref name="existingApps"/> and stores it in those apps.
        /// Returns the apps the information was collected for.
        /// </summary>
        IEnumerable<IISApp> GetAppsInfo(IEnumerable<IISApp> existingApps);
    }
}
