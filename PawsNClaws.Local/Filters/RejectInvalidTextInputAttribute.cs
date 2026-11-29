using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Primitives;

namespace PawsNClaws.Local.Filters;

public sealed class RejectInvalidTextInputAttribute : ActionFilterAttribute
{
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (ContainsInvalidText(request.Query) ||
            (request.HasFormContentType &&
             ContainsInvalidText(await request.ReadFormAsync(context.HttpContext.RequestAborted))))
        {
            context.Result = new BadRequestObjectResult("An input contains an unsupported control character. Remove it and try again.");
            return;
        }

        await next();
    }

    private static bool ContainsInvalidText(IEnumerable<KeyValuePair<string, StringValues>> fields) =>
        fields.Any(field => field.Value.Any(value => value?.Any(character =>
            char.IsControl(character) && character is not ('\r' or '\n' or '\t')) == true));
}
