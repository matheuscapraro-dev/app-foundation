using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Foundation.Application.Email;

namespace Foundation.Email;

public static class EmailDependencyInjection
{
    /// <summary>
    /// E-mail transacional: no log em desenvolvimento, pelo provedor em produção (<c>Email:Provider</c>).
    /// A configuração é conferida na partida (Brevo sem chave não sobe).
    /// </summary>
    public static IServiceCollection AddFoundationEmail(this IServiceCollection services)
    {
        services.AddOptions<EmailOptions>()
            .BindConfiguration(EmailOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton<LogEmailSender>();
        services.AddHttpClient<BrevoEmailSender>((provider, client) =>
        {
            var brevo = provider.GetRequiredService<IOptions<EmailOptions>>().Value.Brevo;
            client.BaseAddress = brevo.BaseAddress;
            client.Timeout = TimeSpan.FromSeconds(15);
            if (!string.IsNullOrEmpty(brevo.ApiKey))
            {
                client.DefaultRequestHeaders.Add("api-key", brevo.ApiKey);
            }
        });

        // TryAdd: quem compõe o processo (uma prova, por exemplo) pode registrar outro envio antes.
        services.TryAddTransient<IEmailSender>(provider =>
            provider.GetRequiredService<IOptions<EmailOptions>>().Value.Provider switch
            {
                EmailProvider.Brevo => provider.GetRequiredService<BrevoEmailSender>(),
                _ => provider.GetRequiredService<LogEmailSender>(),
            });

        return services;
    }
}
