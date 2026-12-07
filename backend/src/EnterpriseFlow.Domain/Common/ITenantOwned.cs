namespace EnterpriseFlow.Domain.Common;

// Every entity that belongs to one organization implements this.
// In Part 2, EF Core uses it to add "WHERE OrganizationId = @currentOrg" automatically.
public interface ITenantOwned
{
    Guid OrganizationId { get; }
}