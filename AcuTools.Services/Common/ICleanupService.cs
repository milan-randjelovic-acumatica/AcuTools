
namespace AcuTools.Services.Common
{
    public interface ICleanupService : IUtilityService
    {
        IEnumerable<IISApp> GetAllApps();
        /// <summary>
        /// Cleans up <paramref name="apps"/>, doing only what is enabled in <paramref name="cleanupParameters"/>.
        /// </summary>
        void Cleanup(IEnumerable<IISApp> apps, CleanupParameters cleanupParameters, CancellationToken cancellationToken = default);
    }
}
