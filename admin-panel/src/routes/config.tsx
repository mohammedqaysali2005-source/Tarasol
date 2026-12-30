import { createFileRoute } from "@tanstack/react-router";
import { Config } from "../components/admin/Config";
export const Route = createFileRoute("/config")({
  head: () => ({
    meta: [
      { title: "الإعدادات والمرجعيات | تراسل" },
      {
        name: "description",
        content:
          "الإعدادات والمرجعيات — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "الإعدادات والمرجعيات | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: Config,
});
