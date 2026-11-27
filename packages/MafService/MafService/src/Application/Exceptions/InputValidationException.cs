using MafService.Domain;

namespace MafService.Application.Exceptions;

public sealed class InputValidationException(string message) : DomainException(message);
