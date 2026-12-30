import { createFileRoute } from "@tanstack/react-router";
import { Permissions } from "../components/admin/Permissions";
export const Route = createFileRoute("/permissions")({
  head: () => ({
    meta: [
      { title: "الصلاحيات والوصول | تراسل" },
      {
        name: "description",
        content:
          "الصلاحيات والوصول — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "الصلاحيات والوصول | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: Permissions,
});
