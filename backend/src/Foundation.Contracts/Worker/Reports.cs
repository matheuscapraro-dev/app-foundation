namespace Foundation.Contracts.Worker;

/// <summary>Dados de <see cref="MessageTypes.WorkerReportGenerateV1"/>. Schema: <c>schemas/worker/report.generate.v1.json</c>.</summary>
public sealed record ReportGenerateV1(Guid RequestId, string Title);

/// <summary>Dados de <see cref="MessageTypes.WorkerReportGeneratedV1"/>. Schema: <c>schemas/worker/report.generated.v1.json</c>.</summary>
public sealed record ReportGeneratedV1(Guid RequestId, bool Succeeded);
