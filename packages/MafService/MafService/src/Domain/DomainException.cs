namespace MafService.Domain;

public class DomainException(string businessMessage) : Exception(businessMessage);
