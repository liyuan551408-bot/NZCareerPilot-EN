using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Api.Controllers;
using NZCareerPilot.Application.Hiring;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Infrastructure;

namespace NZCareerPilot.Api.Auth;

public enum Workspace { Seeker, Employer, Admin }

public sealed class WorkspaceAccess(ICurrentUser actor, PortalAdmins admins, CareerDbContext db)
    : IAsyncAuthorizationFilter
{
    public async Task<Workspace> Resolve(CancellationToken ct)
    {
        if (actor.Id is not Guid id) throw new UnauthorizedAccessException();
        if (admins.Ids.Contains(id)) return Workspace.Admin;
        return await db.Set<NZCareerPilot.Domain.Hiring.Company>().AnyAsync(c => c.OwnerId == id, ct)
            ? Workspace.Employer : Workspace.Seeker;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        var controller = context.RouteData.Values["controller"] as string;
        if (controller == "Auth" || actor.Id is null) return;

        var role = await Resolve(request.HttpContext.RequestAborted);
        var allowed = controller == "Hiring"
            ? context.RouteData.Values["action"] switch
            {
                nameof(HiringController.Queue) or nameof(HiringController.Review) => role == Workspace.Admin,
                nameof(HiringController.Register) => role != Workspace.Admin,
                nameof(HiringController.Company) or nameof(HiringController.Create)
                    or nameof(HiringController.Close) or nameof(HiringController.Advance) => role == Workspace.Employer,
                _ => role == Workspace.Seeker
            }
            : role == Workspace.Seeker;
        if (!allowed) context.Result = new ForbidResult();
    }
}

