# Modelo de segurança da base

O que a base garante e o que fica com cada app. O documento de cada app (`docs/modelo-de-seguranca.md` dele) parte daqui.

## O que a base garante

| Tema | Controle | Onde |
| --- | --- | --- |
| Entrada | OIDC com PKCE conduzido pela API; o navegador nunca vê token, só um cookie de sessão HttpOnly (`__Host-` com HTTPS) | `Foundation.Identity.AspNetCore` |
| E-mail confirmado | Convite e vínculo por e-mail exigem `email_verified`; sem a claim, só com `TrustEmail`, que recusa diretório múltiplo da Microsoft | `ExternalProviders.cs` |
| Sessão | Guardada no banco, revogável, com expiração por inatividade e absoluta | `Foundation.Identity` |
| Isolamento entre empresas | Filtro automático em toda leitura de `ITenantOwned` e barreira de escrita que recusa dado de outra empresa | `Foundation.Persistence` |
| Permissão | `RequirePermission` por rota; sem ela, a rota ainda exige alguém logado (só `AllowAnonymous` explícito abre) | `Foundation.Web`, `Foundation.Identity` |
| CSRF, cabeçalhos, limites | Origem conferida em toda escrita, cabeçalhos de segurança, limite por pessoa, empresa e IP | `Foundation.Web` |
| Auditoria | Toda mudança com autor, antes e depois, na mesma transação | `Foundation.Audit` |
| Arquivos | Envio direto ao storage por link assinado; só valem depois de conferidos pelos bytes; cota por empresa | `Foundation.Files` |
| Chamada entre serviços | Token de máquina conferido na API (emissor, audiência, cliente aceito) e a pessoa em nome de quem se chama | `Foundation.ServiceAuth` |
| Barramento | Um usuário por app, com permissões geradas do catálogo; mensagem conferida contra o contrato ao publicar e ao ler | `Foundation.Messaging`, `nats/` |
| Agentes | `/mcp` só com token do provedor, na empresa e no papel da pessoa | `Foundation.Mcp` |
| Segredos no banco | Chaves do Data Protection cifradas por certificado, quando `DataProtection:Certificate` está configurado | `Foundation.Persistence` |

## O que fica com o app

- Dizer a permissão de cada rota e conferir o acesso a cada registro, quando nem todos da empresa veem tudo.
- Marcar como `ITenantOwned` toda entidade de empresa, com uma prova de isolamento por módulo.
- Tirar da auditoria (`Ignore`) o que é segredo, com o motivo.
- Dizer quem lê as notas e os arquivos de cada registro (`INoteTargets`, `IStoredFileUsage`).
- Tratar conteúdo de fora (e-mail, webhook, arquivo) como dado, nunca como instrução.

## O que depende do ambiente

- **`Auth:Providers:microsoft:Authority` com o id de um diretório só.** Com `common`, `organizations` ou `consumers` e
  `TrustEmail`, a API não sobe.
- **`Security:TrustedNetworks`** só com a rede do proxy: é ela que decide de quem se aceita o IP do cliente.
- **`DataProtection:Certificate` em produção**: sem ele, as chaves ficam sem cifra no banco e a partida avisa no log.
- Banco e NATS sem porta aberta para fora.
