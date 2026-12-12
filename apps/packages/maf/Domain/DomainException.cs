namespace Maf.Domain;

public class DomainException(string businessMessage) : Exception(businessMessage);
