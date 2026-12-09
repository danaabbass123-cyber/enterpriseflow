namespace EnterpriseFlow.Domain.Common;

// Marker: every change to an entity with this interface is written to the audit log automatically.
// Same idea as ITenantOwned: a label on the class, and the DbContext does the work.
public interface IAuditable;