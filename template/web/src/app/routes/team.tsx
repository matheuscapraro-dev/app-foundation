import { TeamScreen } from "@foundation/app-shell/members/team-screen";
import { ROLE_DESCRIPTIONS } from "@/features/members/model";

export function TeamPage() {
  return <TeamScreen roleDescriptions={ROLE_DESCRIPTIONS} />;
}
