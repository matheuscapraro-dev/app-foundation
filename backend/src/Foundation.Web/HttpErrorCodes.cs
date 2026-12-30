using Microsoft.AspNetCore.Http;

namespace Foundation.Web;

/// <summary>Códigos de erro gerados pela camada HTTP (os de negócio ficam no domínio de cada app).</summary>
public static class HttpErrorCodes
{
    public const string Forbidden = "auth.forbidden";
    public const string CrossSiteRequest = "security.cross_site_request";
    public const string RateLimited = "rate_limit.exceeded";
    public const string MalformedRequest = "request.malformed";
    public const string NotFound = "resource.not_found";
    public const string Duplicate = "conflict.duplicate";
    public const string ConcurrentUpdate = "conflict.concurrent_update";
    public const string Unexpected = "server.unexpected";

    /// <summary>Código e mensagem padrão para respostas de erro que o framework gera sozinho.</summary>
    public static (string Code, string Detail) ForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => (MalformedRequest, "Não foi possível ler a requisição. Confira o formato dos dados enviados."),
        StatusCodes.Status403Forbidden => (Forbidden, "Você não tem permissão para fazer isso."),
        StatusCodes.Status404NotFound => (NotFound, "O recurso solicitado não existe."),
        StatusCodes.Status405MethodNotAllowed => ("request.method_not_allowed", "Este endereço não aceita esse tipo de operação."),
        StatusCodes.Status413PayloadTooLarge => ("request.too_large", "A requisição é maior do que o permitido."),
        StatusCodes.Status415UnsupportedMediaType => ("request.unsupported_media_type", "Envie os dados como JSON."),
        StatusCodes.Status429TooManyRequests => (RateLimited, "Muitas requisições em pouco tempo. Aguarde um instante e tente de novo."),
        >= StatusCodes.Status500InternalServerError => (Unexpected, "Algo deu errado do nosso lado. Tente de novo; se continuar, informe o código de suporte."),
        _ => ($"http.{statusCode}", "Não foi possível concluir a requisição."),
    };
}
