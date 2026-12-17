namespace FeedKitchen.Domain;

/// <summary>
/// A command was rejected because it would break an invariant of the domain model.
/// </summary>
public class DomainException(string message) : Exception(message);
