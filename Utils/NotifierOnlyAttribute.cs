using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PeoplePro.DbContext;

namespace PeoplePro.Utils;

/// <summary>
/// Allows only active users who have the "Notifier" access. Use together with [Authorize].
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class NotifierOnlyAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var empCode = context.HttpContext.User.FindFirst("EmpCode")?.Value;
        if (string.IsNullOrEmpty(empCode))
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        var configuration = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        var access = new Security(configuration).GetUserAccessGet(empCode);
        if (!access.IsActive || !access.Notifier)
        {
            context.Result = new ContentResult
            {
                StatusCode = 403,
                Content = "You are not allowed to send notifications."
            };
            return;
        }

        await next();
    }
}
