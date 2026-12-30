namespace TemplateApp.Worker;

// Classe explícita (em vez de instruções de nível superior) para não haver dois tipos `Program`
// globais quando as provas referenciam a API e o worker ao mesmo tempo.
internal static class Program
{
    public static Task Main(string[] args) => WorkerHost.Build(args).RunAsync();
}
