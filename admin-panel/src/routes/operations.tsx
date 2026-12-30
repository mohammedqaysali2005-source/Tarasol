import { createFileRoute } from "@tanstack/react-router";
import { Operations } from "../components/admin/Operations";
export const Route = createFileRoute("/operations")({
  head: () => ({
    meta: [
      { title: "الخادم والنسخ الاحتياطي | تراسل" },
      {
        name: "description",
        content:
          "الخادم والنسخ الاحتياطي — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "الخادم والنسخ الاحتياطي | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: Operations,
});
