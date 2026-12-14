using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.Api.Common;

public static class ApiProblemDetails
{
    public static IResult Validation(string detail) => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest,
        title: "Solicitud inválida",
        detail: detail,
        type: "https://httpstatuses.com/400");
}
