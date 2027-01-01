using System.Net;
using LightsOut.Api.Features.Accounts.Requests;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Confirms an email address with a link and the password of the sign-up.</summary>
public interface IEmailConfirmationService
{
    /// <summary>Returns null if the address is confirmed now, and otherwise the reason.</summary>
    Task<ProblemHttpResult?> ConfirmAsync(ConfirmEmailRequest request, IPAddress visitor);
}
