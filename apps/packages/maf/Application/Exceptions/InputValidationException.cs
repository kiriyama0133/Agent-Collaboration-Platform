using Maf.Domain;

namespace Maf.Application.Exceptions;

public sealed class InputValidationException(string message) : DomainException(message);
