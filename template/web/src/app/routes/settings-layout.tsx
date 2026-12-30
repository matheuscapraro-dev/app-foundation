import { BellIcon, HistoryIcon, ListChecksIcon, PaletteIcon, TagsIcon, UserRoundIcon } from "lucide-react";
import { useCan } from "@foundation/app-shell/identity/session";
import { SettingsLayout, type SettingsGroup } from "@foundation/app-shell/settings/settings-layout";
import { NOTIFICATION_TOPICS } from "@/features/notifications/topics";
import { Permission } from "@/features/session/model";

/**
 * O menu das configurações do app, na moldura da casca (SettingsLayout): o que é seu (conta, avisos, aparência) e o
 * que é da empresa. Quem não tem permissão para um assunto não vê o item. Página nova entra aqui e no roteador.
 */
export function SettingsArea() {
  const canManage = useCan(Permission.SettingsManage);
  const canSeeAudit = useCan(Permission.AuditRead);

  const groups: SettingsGroup[] = [
    {
      title: "Você",
      links: [
        { title: "Conta", to: "/settings", icon: UserRoundIcon, visible: true },
        {
          title: "Avisos",
          to: "/settings/notifications",
          icon: BellIcon,
          visible: NOTIFICATION_TOPICS.length > 0,
        },
        { title: "Aparência", to: "/settings/appearance", icon: PaletteIcon, visible: true },
      ],
    },
    {
      title: "Empresa",
      links: [
        { title: "Etiquetas", to: "/settings/labels", icon: TagsIcon, visible: canManage },
        { title: "Auditoria", to: "/settings/audit", icon: HistoryIcon, visible: canSeeAudit },
        { title: "Primeiros passos", to: "/settings/setup", icon: ListChecksIcon, visible: true },
      ],
    },
  ];

  return <SettingsLayout groups={groups} />;
}
