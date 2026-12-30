using System.ComponentModel.DataAnnotations;

namespace Foundation.Messaging;

/// <summary>Configuração da mensageria de um app (seção <c>Messaging</c>).</summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>O id do app no ecossistema (<c>worker</c>, <c>sample</c>): vai no <c>source</c> e nomeia a fila de falhas.</summary>
    [Required]
    [RegularExpression("^[a-z][a-z0-9-]{1,30}$")]
    public string App { get; set; } = string.Empty;

    /// <summary>
    /// Confere cada mensagem contra o contrato antes de publicar. Ligado sempre; existe para teste de
    /// carga, onde a validação mediria a si mesma.
    /// </summary>
    public bool ValidateOnPublish { get; set; } = true;

    /// <summary>Réplicas dos streams que o app cria: 1 com o NATS de um nó, 3 no cluster.</summary>
    [Range(1, 5)]
    public int StreamReplicas { get; set; } = 1;

    /// <summary>Prefixo dos assuntos da fila de falhas. Só os testes mudam isto.</summary>
    [RegularExpression("^[a-z0-9]+(\\.[a-z0-9]+)*$")]
    public string DeadLetterPrefix { get; set; } = "foundation.dlq";

    /// <summary>O stream que guarda a fila de falhas (o <c>DLQ</c> da plataforma). Só os testes mudam isto.</summary>
    [RegularExpression("^[A-Za-z0-9_-]{1,64}$")]
    public string DeadLetterStream { get; set; } = "DLQ";

    /// <summary>Cria e atualiza na subida os streams que o catálogo diz que são do app (e os da plataforma).</summary>
    public bool ProvisionStreams { get; set; } = true;

    public string Source => $"foundation://{App}";

    public string DeadLetterSubject(string type) => $"{DeadLetterPrefix}.{App}.{type}";
}
