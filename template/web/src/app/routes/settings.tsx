import { Card, CardContent } from "@foundation/ui/components/card";
import { Page, PageHeader } from "@foundation/ui/composed/page";
import { AppearanceSettings } from "@/features/preferences/components/appearance-settings";
import { brand } from "@/lib/brand";

// A conta e os avisos são páginas da casca (AccountSettingsScreen, NotificationSettingsScreen); a aparência é do app,
// que conhece as preferências dele.

/** A aparência: tema, cores e densidade, só neste aparelho. */
export function AppearanceSettingsPage() {
  return (
    <Page className="max-w-3xl">
      <PageHeader title="Aparência" description={`Como o ${brand.name} aparece para você neste aparelho.`} />
      <Card>
        <CardContent>
          <AppearanceSettings />
        </CardContent>
      </Card>
    </Page>
  );
}
