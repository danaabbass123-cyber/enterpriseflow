namespace EnterpriseFlow.Application.Common;

// Thrown by the unit of work when a UNIQUE index refused a row (for example the same Idempotency-Key twice
// at the exact same moment). Infrastructure translates SQL Server's error into this, like ConcurrencyConflictException.
public sealed class DuplicateKeyException()
    : Exception("A record with the same unique value already exists.");