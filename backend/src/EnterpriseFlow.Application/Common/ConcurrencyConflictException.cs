namespace EnterpriseFlow.Application.Common;

// Thrown by the unit of work when the database refused a save because the RowVersion changed.
// Application cannot see EF Core's own exception type (Concept 4), so Infrastructure translates it into this one.
public sealed class ConcurrencyConflictException()
    : Exception("The record was changed by someone else.");