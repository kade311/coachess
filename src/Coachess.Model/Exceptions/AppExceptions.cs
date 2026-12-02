namespace Coachess.Model.Exceptions;

public abstract class AppException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public class NotFoundException(string message) : AppException(message, 404);

public class BusinessException(string message) : AppException(message, 400);

public class ConflictException(string message) : AppException(message, 409);

public class ForbiddenException(string message) : AppException(message, 403);

public class UnauthorizedAppException(string message) : AppException(message, 401);

public class PaymentProviderException(string message) : AppException(message, 502);

public class ValidationAppException(string field, string message) : AppException(message, 400)
{
    public IDictionary<string, string[]> Errors { get; } = new Dictionary<string, string[]> { [field] = [message] };
}
