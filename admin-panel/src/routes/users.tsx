import { createFileRoute } from "@tanstack/react-router";
import { Users } from "../components/admin/Users";
export const Route = createFileRoute("/users")({
  head: () => ({
    meta: [
      { title: "المستخدمون والجلسات | تراسل" },
      {
        name: "description",
        content:
          "المستخدمون والجلسات — لوحة تحكم إدارة تقنية المعلومات المستقلة، نظام تراسل للمراسلات الإدارية",
      },
      { property: "og:title", content: "المستخدمون والجلسات | تراسل" },
      {
        property: "og:description",
        content: "بوابة الحوكمة المستقلة — منظومة الإدارة الإلكترونية",
      },
      { property: "og:type", content: "website" },
      { name: "twitter:card", content: "summary" },
    ],
  }),
  component: Users,
});
