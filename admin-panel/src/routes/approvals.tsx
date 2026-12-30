import { createFileRoute } from "@tanstack/react-router";
import { Approvals } from "../components/admin/Approvals";
export const Route = createFileRoute("/approvals")({
  head: () => ({
    meta: [
      { title: "التفويضات والاعتمادات | تراسل" },
      {
        name: "description",
        content:
          "التفويضات والاعتمادات — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "التفويضات والاعتمادات | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: Approvals,
});
