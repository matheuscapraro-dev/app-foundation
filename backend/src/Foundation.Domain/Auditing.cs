namespace Foundation.Domain;

/// <summary>
/// Fica fora da trilha de auditoria: na classe, a entidade inteira (fila, projeção, índice, registro de
/// sessão); na propriedade, só aquele campo (contador, valor derivado). Toda outra entidade do modelo é
/// auditada sem pedir.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property, Inherited = true)]
public sealed class NotAuditedAttribute : Attribute;

/// <summary>
/// Campo sensível (segredo, credencial, token): a auditoria registra que mudou, nunca o valor.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class AuditMaskedAttribute : Attribute;
