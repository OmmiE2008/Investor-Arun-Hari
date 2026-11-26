using System.IdentityModel.Tokens.Jwt;
using Sureshot.Application.Common;
using Sureshot.Infrastructure.Security;

namespace Sureshot.Api.Infrastructure;

public class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private HttpContext? Ctx => accessor.HttpContext;

    public Guid? UserId => Guid.TryParse(Ctx?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id : null;
    public bool MfaVerified => Ctx?.User.FindFirst(SureshotClaims.Mfa)?.Value == "1";
    public Guid SessionId => Guid.TryParse(Ctx?.User.FindFirst(SureshotClaims.Session)?.Value, out var id) ? id : Guid.Empty;
    public string? IpAddress => Ctx?.Connection.RemoteIpAddress?.ToString();
}
