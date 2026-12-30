import { BuildingIcon } from "lucide-react";
import {
  DropdownMenuGroup,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
} from "@foundation/ui/components/dropdown-menu";
import { useSwitchTenant } from "@foundation/app-shell/identity/queries";
import { useMe } from "@foundation/app-shell/identity/session";

/**
 * As empresas da pessoa, dentro do menu da conta. Só aparece para quem está em mais de uma:
 * trocar abre outra sessão e recarrega a área logada na empresa escolhida.
 */
export function TenantSwitcherItems() {
  const me = useMe();
  const switchTenant = useSwitchTenant();

  if (me.memberships.length < 2) {
    return null;
  }

  return (
    <>
      <DropdownMenuGroup>
        <DropdownMenuLabel>Empresa</DropdownMenuLabel>
        <DropdownMenuRadioGroup
          value={me.tenant.id}
          onValueChange={(tenantId: string) => {
            if (tenantId !== me.tenant.id) {
              switchTenant.mutate(tenantId);
            }
          }}
        >
          {me.memberships.map((membership) => (
            <DropdownMenuRadioItem
              key={membership.tenantId}
              value={membership.tenantId}
              disabled={switchTenant.isPending}
            >
              <BuildingIcon />
              {membership.tenantName}
            </DropdownMenuRadioItem>
          ))}
        </DropdownMenuRadioGroup>
      </DropdownMenuGroup>
      <DropdownMenuSeparator />
    </>
  );
}
