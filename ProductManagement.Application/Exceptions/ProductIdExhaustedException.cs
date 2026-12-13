namespace ProductManagement.Application.Exceptions;

public sealed class ProductIdExhaustedException : Exception
{
    public ProductIdExhaustedException(Exception innerException)
        : base("All six-digit product IDs have been allocated. Contact the administrator.", innerException)
    {
    }
}
