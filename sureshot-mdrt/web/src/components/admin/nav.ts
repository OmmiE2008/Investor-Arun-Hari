import { can } from "@/components/admin/context";
import type { Tone } from "@/components/icons";

export type NavItem = { href: string; icon: string; tone: Tone; label: string; permission: string | string[] };

/** The pages used every day: always visible in the side menu and in the phone's bottom bar. */
export const DAILY: NavItem[] = [
  { href: "/admin/approvals", icon: "check", tone: "green", label: "Approvals", permission: ["leave.approve", "business.verify", "community.moderate", "goals.reset.approve"] },
  { href: "/admin/mentoring", icon: "chat", tone: "teal", label: "Questions", permission: "mentorship.respond" },
  { href: "/admin/agents", icon: "users", tone: "purple", label: "Agents", permission: "users.view" },
  { href: "/admin/reports", icon: "chart", tone: "blue", label: "Reports", permission: "reports.view" },
  { href: "/admin/intelligence", icon: "sparkle", tone: "red", label: "Alerts and health", permission: ["alerts.manage", "reports.view", "mdrt.configure"] },
];

/** Everything else, in groups that open one at a time. One icon and colour per area. */
export const NAV: { section: string; items: NavItem[] }[] = [
  { section: "Programme", items: [
    { href: "/admin/cohorts", icon: "cohort", tone: "purple", label: "Cohorts", permission: "cohorts.view" },
    { href: "/admin/assessment", icon: "compass", tone: "teal", label: "Assessment", permission: ["assessment.view", "assessment.configure"] },
    { href: "/admin/goals", icon: "plan", tone: "red", label: "Goals", permission: "goals.view" },
    { href: "/admin/daily", icon: "check", tone: "green", label: "Daily tasks", permission: ["daily.view", "leave.approve"] },
    { href: "/admin/calendar", icon: "calendar", tone: "blue", label: "Calendar", permission: "daily.view" },
    { href: "/admin/competitions", icon: "trophy", tone: "amber", label: "Competitions", permission: "competitions.manage" },
  ] },
  { section: "Learning", items: [
    { href: "/admin/academy", icon: "book", tone: "amber", label: "Academy", permission: "academy.manage" },
    { href: "/admin/library", icon: "library", tone: "blue", label: "Library", permission: "content.manage" },
    { href: "/admin/webinars", icon: "video", tone: "teal", label: "Webinars", permission: "webinars.manage" },
    { href: "/admin/practice", icon: "chat", tone: "purple", label: "Sales practice", permission: "mentorship.respond" },
    { href: "/admin/coach-feedback", icon: "sparkle", tone: "red", label: "Coach answers", permission: "content.manage" },
  ] },
  { section: "Community", items: [
    { href: "/admin/community", icon: "users", tone: "amber", label: "Posts", permission: "community.moderate" },
    { href: "/admin/groups", icon: "users", tone: "teal", label: "Groups", permission: "groups.manage" },
    { href: "/admin/engagement", icon: "megaphone", tone: "blue", label: "Messages", permission: "notify.send" },
    { href: "/admin/rewards", icon: "trophy", tone: "green", label: "Rewards", permission: "rewards.approve" },
    { href: "/admin/notices", icon: "notice", tone: "red", label: "Notices", permission: "notices.manage" },
    { href: "/admin/accountability", icon: "shield", tone: "red", label: "Accountability", permission: ["accountability.cases", "accountability.policies", "accountability.decide"] },
  ] },
  { section: "Accounts and setup", items: [
    { href: "/admin/access-requests", icon: "userplus", tone: "amber", label: "Account requests", permission: "users.approve" },
    { href: "/admin/import", icon: "upload", tone: "blue", label: "Bulk import", permission: "users.create" },
    { href: "/admin/staff", icon: "key", tone: "purple", label: "Staff and roles", permission: "roles.manage" },
    { href: "/admin/switches", icon: "toggle", tone: "green", label: "Module switches", permission: "flags.manage" },
    { href: "/admin/settings", icon: "settings", tone: "gray", label: "Settings", permission: "settings.manage" },
    { href: "/admin/languages", icon: "globe", tone: "teal", label: "Languages", permission: "translations.manage" },
    { href: "/admin/audit", icon: "list", tone: "gray", label: "Audit log", permission: "audit.view" },
    { href: "/admin/privacy", icon: "shield", tone: "gray", label: "Data requests", permission: "privacy.requests" },
  ] },
];

export const allowed = (me: Parameters<typeof can>[0], p: string | string[]) => (Array.isArray(p) ? p.some((x) => can(me, x)) : can(me, p));
