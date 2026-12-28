import { useAuth } from "@/auth/AuthContext";
import { Page } from "@/components/Page";
import { PageHeader } from "@/components/PageHeader";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import type { AddressTab } from "@/hooks/useAddressTab";
import { useRememberedAddressTab } from "@/hooks/useRememberedAddressTab";
import { PartitionOrderTab } from "./PartitionOrderTab";
import { ReleaseLineageTab } from "./ReleaseLineageTab";
import { ScheduleOrderTab } from "./ScheduleOrderTab";

const TABS: readonly AddressTab<"schedules" | "partition" | "releases">[] = [
  { value: "schedules", label: "Schedules" },
  { value: "partition", label: "Partition" },
  { value: "releases", label: "Releases" },
];

/**
 * Order (osdu/docs/reference/concepts/osdu-order.md): the order records reach OSDU in, read from what OSDU's schemas say
 * each kind refers to. Lineage orders each repository's flows by it, so a schedule runs them in that order; across
 * schedules nothing waits, and the Schedules tab shows which schedules run best before which and whether their fires fall
 * that way. The Partition tab shows a partition's order with every repository's deliveries, and Releases OSDU's own
 * lineage, release by release.
 */
export default function OrderPage() {
  const { hasScope } = useAuth();
  const [tab, openTab] = useRememberedAddressTab("sqlflow.osdu.order.tab", TABS, "schedules");

  return (
    <Page data-testid="page-delivery-order">
      <PageHeader
        title="Order"
        subtitle="The order records reach OSDU in, from what each kind refers to. Each repository's flows run in it; schedules are shown against it."
      />
      <Tabs value={tab} onValueChange={openTab}>
        <TabsList data-testid="order-tabs">
          {TABS.map(({ value, label }) => (
            <TabsTrigger key={value} value={value} data-testid={`order-tab-${value}`}>{label}</TabsTrigger>
          ))}
        </TabsList>
        <TabsContent value="schedules">
          <ScheduleOrderTab />
        </TabsContent>
        <TabsContent value="partition">
          <PartitionOrderTab />
        </TabsContent>
        <TabsContent value="releases">
          <ReleaseLineageTab canBuild={hasScope("operate")} />
        </TabsContent>
      </Tabs>
    </Page>
  );
}
