namespace TemplateApp.Application.Abstractions;

/// <summary>
/// Os nomes dos registros do app na trilha de auditoria: gravados no banco e pedidos pela tela
/// (<c>web/src/features/audit/model.ts</c>). Não mudam: renomear separa o passado do futuro.
/// </summary>
public static class AuditNames
{
    // Uma constante por registro do app que a tela abre, ex.: public const string Order = "order";
    /// <summary>A nota da equipe (da plataforma).</summary>
    public const string Note = "note";
}
