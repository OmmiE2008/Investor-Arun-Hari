"use client";

import { createContext, useContext } from "react";
import { Me } from "@/lib/api";

export const MeContext = createContext<Me | null>(null);
export const useAdminMe = () => useContext(MeContext)!;
export const can = (me: Me, permission: string) => me.permissions.includes(permission);
