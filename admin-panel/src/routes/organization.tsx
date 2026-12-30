import { createFileRoute } from "@tanstack/react-router";
import { Organization } from "../components/admin/Organization";
export const Route = createFileRoute("/organization")({
  head: () => ({
    meta: [
      { title: "الهيكل الإداري | تراسل" },
      {
        name: "description",
        content:
          "الهيكل الإداري — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "الهيكل الإداري | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: Organization,
});
