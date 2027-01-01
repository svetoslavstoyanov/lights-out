using System.Net;
using LightsOut.Api.Features.Accounts.Requests;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Sets a new password with a link.</summary>
public interface IPasswordResetService
{
    /// <summary>Returns null if the new password is set, and otherwise the reason.</summary>
    Task<ProblemHttpResult?> ResetAsync(ResetPasswordRequest request, IPAddress visitor);
}
