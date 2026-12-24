using ClienteScore.Application;

namespace ClienteScore.Api;

public sealed class ContextoDeAcessoHttp(IHttpContextAccessor accessor) : IContextoDeAcesso
{
    // Enquanto a API não tem autenticação, todo acesso é anônimo; com ela, o usuário passa a aparecer aqui.
    public string Ator => accessor.HttpContext?.User.Identity?.Name ?? "anonimo";

    public string? Origem => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? TraceId => accessor.HttpContext?.TraceIdentifier;
}
