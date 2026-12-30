import { createFileRoute } from "@tanstack/react-router";
import { Calendar } from "../components/admin/Calendar";
export const Route = createFileRoute("/calendar")({
  head: () => ({
    meta: [
      { title: "السنوات والتقويم | تراسل" },
      {
        name: "description",
        content:
          "السنوات والتقويم — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "السنوات والتقويم | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: Calendar,
});
