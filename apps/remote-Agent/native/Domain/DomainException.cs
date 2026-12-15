namespace Maf.Agent.Domain;

public class DomainException(string message) : Exception(message);

public sealed class InputValidationException(string message) : DomainException(message);

public sealed class NotFoundException(string message) : DomainException(message);

public sealed class AiProviderNotConfiguredException(string message) : DomainException(message);

public sealed class SearchNotConfiguredException(string message) : DomainException(message);

public sealed class SearchProviderException(string message) : DomainException(message);
