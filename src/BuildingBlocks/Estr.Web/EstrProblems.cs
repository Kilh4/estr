using Microsoft.AspNetCore.Http;

namespace Estr.Web;

/// <summary>Error answers: RFC 9457 problem details with a stable <c>code</c> and an Arabic message that says what to do next.</summary>
public static class EstrProblems
{
    public static IResult Problem(int status, string code, string message) =>
        Results.Problem(title: message, detail: message, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });

    public static IResult NotFound(string code, string message) => Problem(StatusCodes.Status404NotFound, code, message);

    public static IResult MissingIdempotencyKey() => Problem(
        StatusCodes.Status400BadRequest,
        "request.idempotency_key_missing",
        "كل طلب كتابة يحتاج ترويسة Idempotency-Key فريدة. أنشئ مفتاحًا جديدًا (UUID) لهذا الطلب وأعد الإرسال.");
}
