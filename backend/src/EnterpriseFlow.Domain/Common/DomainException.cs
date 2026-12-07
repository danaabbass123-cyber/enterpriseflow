namespace EnterpriseFlow.Domain.Common;

// Thrown when a business rule is broken. The Application layer validates first,
// so this is the last safety net: the entity can never end up in an invalid state.
public sealed class DomainException(string message) : Exception(message);