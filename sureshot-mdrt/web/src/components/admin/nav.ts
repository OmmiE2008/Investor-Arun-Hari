import type { Tone } from "@/components/icons";

/** Admin menu: one icon and colour per area, shared by the side menu and the dashboard tiles. */
export const NAV: { section: string; items: { href: string; icon: string; tone: Tone; label: string; permission: string | string[] }[] }[] = [
  { section: "Act", items: [
    { href: "/admin/approvals", icon: "check", tone: "green", label: "Approvals", permission: ["leave.approve", "business.verify", "community.moderate", "goals.reset.approve"] },
    { href: "/admin/mentoring", icon: "chat", tone: "teal", label: "Mentoring", permission: "mentorship.respond" },
    { href: "/admin/reports", icon: "chart", tone: "blue", label: "Reports", permission: "reports.view" },
    { href: "/admin/intelligence", icon: "sparkle", tone: "red", label: "Intelligence", permission: ["alerts.manage", "reports.view", "mdrt.configure"] },
    { href: "/admin/daily", icon: "check", tone: "blue", label: "Daily tasks", permission: ["daily.view", "leave.approve"] },
    { href: "/admin/community", icon: "users", tone: "amber", label: "Community", permission: "community.moderate" },
    { href: "/admin/practice", icon: "chat", tone: "purple", label: "Role-play practice", permission: "mentorship.respond" },
  ] },
  { section: "People", items: [
    { href: "/admin/agents", icon: "users", tone: "purple", label: "Agents", permission: "users.view" },
    { href: "/admin/import", icon: "upload", tone: "gray", label: "Bulk import", permission: "users.create" },
    { href: "/admin/access-requests", icon: "userplus", tone: "amber", label: "Access requests", permission: "users.approve" },
    { href: "/admin/staff", icon: "key", tone: "gray", label: "Staff and roles", permission: "roles.manage" },
    { href: "/admin/notices", icon: "notice", tone: "red", label: "Notices", permission: "notices.manage" },
    { href: "/admin/groups", icon: "users", tone: "teal", label: "Groups", permission: "groups.manage" },
    { href: "/admin/accountability", icon: "shield", tone: "red", label: "Accountability", permission: ["accountability.cases", "accountability.policies", "accountability.decide"] },
    { href: "/admin/rewards", icon: "trophy", tone: "green", label: "Rewards", permission: "rewards.approve" },
  ] },
  { section: "Programme", items: [
    { href: "/admin/cohorts", icon: "cohort", tone: "purple", label: "Cohorts", permission: "cohorts.view" },
    { href: "/admin/assessment", icon: "compass", tone: "teal", label: "Assessment", permission: ["assessment.view", "assessment.configure"] },
    { href: "/admin/goals", icon: "plan", tone: "red", label: "Goals", permission: "goals.view" },
    { href: "/admin/calendar", icon: "calendar", tone: "blue", label: "Calendar", permission: "daily.view" },
    { href: "/admin/academy", icon: "book", tone: "amber", label: "Academy", permission: "academy.manage" },
    { href: "/admin/library", icon: "library", tone: "blue", label: "Library", permission: "content.manage" },
    { href: "/admin/coach-feedback", icon: "chat", tone: "teal", label: "Coach answers", permission: "content.manage" },
    { href: "/admin/webinars", icon: "video", tone: "teal", label: "Webinars", permission: "webinars.manage" },
    { href: "/admin/engagement", icon: "megaphone", tone: "amber", label: "Engagement", permission: "notify.send" },
    { href: "/admin/competitions", icon: "trophy", tone: "purple", label: "Competitions", permission: "competitions.manage" },
  ] },
  { section: "Governance", items: [
    { href: "/admin/switches", icon: "toggle", tone: "gray", label: "Module switches", permission: "flags.manage" },
    { href: "/admin/settings", icon: "settings", tone: "gray", label: "Settings", permission: "settings.manage" },
    { href: "/admin/languages", icon: "globe", tone: "teal", label: "Languages", permission: "translations.manage" },
    { href: "/admin/audit", icon: "list", tone: "gray", label: "Audit log", permission: "audit.view" },
    { href: "/admin/privacy", icon: "shield", tone: "gray", label: "Data requests", permission: "privacy.requests" },
  ] },
];

import { can } from "@/components/admin/context";
export const allowed = (me: Parameters<typeof can>[0], p: string | string[]) => (Array.isArray(p) ? p.some((x) => can(me, x)) : can(me, p));
