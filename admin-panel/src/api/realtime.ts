import { HubConnection, HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { getApiBaseUrl, getAuthSession } from "./client";

export interface RealtimeAdminHandlers {
  onSecurityAlert?: (payload: unknown) => void;
  onSessionRevoked?: () => void;
  onBrandingUpdated?: () => void;
}

let activeHub: HubConnection | null = null;

export async function startAdminRealtime(handlers: RealtimeAdminHandlers): Promise<boolean> {
  await stopAdminRealtime();
  const token = getAuthSession()?.accessToken;
  if (!token) return false;

  activeHub = new HubConnectionBuilder()
    .withUrl(`${getApiBaseUrl()}/hubs/notifications`, {
      accessTokenFactory: () => getAuthSession()?.accessToken ?? "",
    })
    .withAutomaticReconnect([0, 2000, 5000, 15000])
    .configureLogging(LogLevel.Warning)
    .build();

  activeHub.on("SecurityAlert", (payload: unknown) => {
    handlers.onSecurityAlert?.(payload);
  });

  activeHub.on("SessionRevoked", () => {
    handlers.onSessionRevoked?.();
  });

  activeHub.on("BrandingUpdated", () => {
    handlers.onBrandingUpdated?.();
  });

  try {
    await activeHub.start();
    return true;
  } catch {
    return false;
  }
}

export async function stopAdminRealtime(): Promise<void> {
  if (activeHub) {
    try {
      await activeHub.stop();
    } catch {
      // Ignore disconnect errors on cleanup
    } finally {
      activeHub = null;
    }
  }
}
