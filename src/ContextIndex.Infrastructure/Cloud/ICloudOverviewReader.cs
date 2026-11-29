using ContextIndex.Core.Security;

namespace ContextIndex.Infrastructure.Cloud;

public interface ICloudOverviewReader
{
    Task<CloudOverview> GetAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken);
}
