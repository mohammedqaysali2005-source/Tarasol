import { createFileRoute } from "@tanstack/react-router";
import { AuditPage } from "../components/admin/Audit";
export const Route = createFileRoute("/audit")({
  head: () => ({
    meta: [
      { title: "سجل التدقيق والدخول | تراسل" },
      {
        name: "description",
        content:
          "سجل التدقيق والدخول — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "سجل التدقيق والدخول | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: AuditPage,
});
