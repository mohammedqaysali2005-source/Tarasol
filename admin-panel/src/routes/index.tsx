import { createFileRoute } from "@tanstack/react-router";
import { Overview } from "../components/admin/Overview";
export const Route = createFileRoute("/")({
  head: () => ({
    meta: [
      { title: "نظرة عامة على النظام | تراسل" },
      {
        name: "description",
        content:
          "نظرة عامة على النظام — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "نظرة عامة على النظام | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: Overview,
});
