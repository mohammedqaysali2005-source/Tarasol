import type { components } from "./schema";

export type AuthLoginRequest = components["schemas"]["AuthLoginRequest"];
export type AuthLoginResponse = components["schemas"]["AuthLoginResponse"];
export type CurrentUserProfileDto = components["schemas"]["CurrentUserProfileDto"];
export type ProblemDetails = components["schemas"]["ProblemDetails"];

export class ApiError extends Error {
  readonly status: number;
  readonly errorCode?: string;
  readonly retryAfterSeconds?: number;

  constructor(status: number, message: string, errorCode?: string, retryAfterSeconds?: number) {
    super(message);
    this.status = status;
    this.errorCode = errorCode;
    this.retryAfterSeconds = retryAfterSeconds;
  }
}

interface StoredAuthSession {
  accessToken: string;
  refreshToken: string;
  user: CurrentUserProfileDto;
}

const SESSION_KEY = "tarasol_admin_auth";

let memorySession: StoredAuthSession | null = null;
let refreshPromise: Promise<boolean> | null = null;
const authClearedListeners = new Set<() => void>();

export function onAuthCleared(listener: () => void): () => void {
  authClearedListeners.add(listener);
  return () => authClearedListeners.delete(listener);
}

let runtimeApiBaseUrl: string | null = null;
let runtimeConfigPromise: Promise<void> | null = null;

export async function loadRuntimeConfig(): Promise<void> {
  if (runtimeApiBaseUrl !== null) return;
  if (runtimeConfigPromise) return runtimeConfigPromise;
  runtimeConfigPromise = (async () => {
    try {
      if (typeof window === "undefined") {
        runtimeApiBaseUrl = "";
        return;
      }
      const injected = (window as unknown as { __TARASOL_CONFIG__?: { apiBaseUrl?: string } })
        .__TARASOL_CONFIG__?.apiBaseUrl;
      if (typeof injected === "string") {
        runtimeApiBaseUrl = injected.trim().replace(/\/+$/, "");
        return;
      }
      const resp = await fetch("/config.json", { cache: "no-store" });
      if (resp.ok) {
        const json = (await resp.json()) as { apiBaseUrl?: string };
        if (typeof json.apiBaseUrl === "string") {
          runtimeApiBaseUrl = json.apiBaseUrl.trim().replace(/\/+$/, "");
          return;
        }
      }
    } catch {
      // Same-origin relative URLs are the production default behind IIS URL Rewrite.
    }
    runtimeApiBaseUrl = "";
  })();
  return runtimeConfigPromise;
}

export function getApiBaseUrl(): string {
  if (runtimeApiBaseUrl !== null) {
    return runtimeApiBaseUrl;
  }
  const configured =
    (import.meta as unknown as { env?: Record<string, string | undefined> }).env
      ?.VITE_API_BASE_URL ?? "";
  return configured.replace(/\/+$/, "");
}

export function getAuthSession(): StoredAuthSession | null {
  return memorySession;
}

export function saveAuthSession(auth: AuthLoginResponse): void {
  // M1-S03: Keep access tokens strictly in memory only (never in browser web storage).
  // Browser refresh is handled via HttpOnly SameSite=Strict refresh cookie issued by the API.
  memorySession = {
    accessToken: auth.accessToken ?? "",
    refreshToken: auth.refreshToken ?? "",
    user: auth.user,
  };
  if (typeof window !== "undefined" && window.sessionStorage) {
    window.sessionStorage.removeItem(SESSION_KEY);
  }
}

export function updateProfileSession(user: CurrentUserProfileDto): void {
  if (!memorySession) return;
  memorySession = { ...memorySession, user };
}

export function clearAuthSession(): void {
  memorySession = null;
  if (typeof window !== "undefined" && window.sessionStorage) {
    window.sessionStorage.removeItem(SESSION_KEY);
  }
  for (const listener of authClearedListeners) {
    try {
      listener();
    } catch {
      // Ignore listener failure during sign-out cleanup
    }
  }
}

async function parseErrorResponse(resp: Response): Promise<ApiError> {
  let message = `تعذر تنفيذ الطلب (${resp.status})`;
  let errorCode: string | undefined;
  let retryAfterSeconds: number | undefined;

  const retryHeader = resp.headers.get("Retry-After");
  if (retryHeader && /^\d+$/.test(retryHeader)) {
    retryAfterSeconds = Number(retryHeader);
  }

  try {
    const text = await resp.text();
    if (text.trim().startsWith("{")) {
      const json = JSON.parse(text) as Record<string, unknown>;
      if (typeof json.detail === "string" && json.detail) {
        message = json.detail;
      } else if (typeof json.title === "string" && json.title) {
        message = json.title;
      }
      if (typeof json.errorCode === "string") {
        errorCode = json.errorCode;
      } else if (typeof json.code === "string") {
        errorCode = json.code;
      }
      if (typeof json.retryAfterSeconds === "number") {
        retryAfterSeconds = json.retryAfterSeconds;
      }
    }
  } catch {
    // Non-JSON response body
  }

  if (resp.status === 423 && !retryAfterSeconds) {
    retryAfterSeconds = 900;
  }

  return new ApiError(resp.status, message, errorCode, retryAfterSeconds);
}

async function tryRefreshToken(): Promise<boolean> {
  if (refreshPromise) {
    return refreshPromise;
  }
  const current = getAuthSession();
  refreshPromise = (async () => {
    try {
      const resp = await fetch(`${getApiBaseUrl()}/api/auth/refresh`, {
        method: "POST",
        credentials: "include",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ refreshToken: current?.refreshToken ?? "" }),
      });
      if (!resp.ok) {
        return false;
      }
      const data = (await resp.json()) as AuthLoginResponse;
      if (!data.accessToken) {
        return false;
      }
      saveAuthSession(data);
      return true;
    } catch {
      return false;
    } finally {
      refreshPromise = null;
    }
  })();

  return refreshPromise;
}

export async function apiFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
  const url = `${getApiBaseUrl()}${path}`;
  const isAnonymousAuth =
    path === "/api/auth/login" ||
    path === "/api/auth/refresh" ||
    path === "/api/setup/status" ||
    path === "/api/setup/initialize" ||
    path === "/api/directory/branding" ||
    path.startsWith("/api/directory/branding/logo");

  const makeHeaders = () => {
    const headers = new Headers(init.headers);
    if (!headers.has("Content-Type") && init.body && typeof init.body === "string") {
      headers.set("Content-Type", "application/json");
    }
    const token = getAuthSession()?.accessToken;
    if (token && !isAnonymousAuth) {
      headers.set("Authorization", `Bearer ${token}`);
    }
    return headers;
  };

  let resp = await fetch(url, { ...init, credentials: "include", headers: makeHeaders() });

  if (resp.status === 401 && !isAnonymousAuth) {
    const refreshed = await tryRefreshToken();
    if (refreshed) {
      resp = await fetch(url, { ...init, credentials: "include", headers: makeHeaders() });
    } else {
      clearAuthSession();
    }
  }

  if (!resp.ok) {
    throw await parseErrorResponse(resp);
  }

  if (resp.status === 204) {
    return undefined as T;
  }

  const contentType = resp.headers.get("content-type") ?? "";
  if (contentType.includes("application/json")) {
    return (await resp.json()) as T;
  }
  return (await resp.text()) as unknown as T;
}

export async function loginAdminWeb(
  username: string,
  password: string,
): Promise<AuthLoginResponse> {
  const auth = await apiFetch<AuthLoginResponse>("/api/auth/login", {
    method: "POST",
    body: JSON.stringify({
      username: username.trim(),
      password,
      clientApp: "AdminWeb",
      deviceName:
        typeof navigator !== "undefined" ? navigator.userAgent.slice(0, 64) : "WebBrowser",
    }),
  });

  if (!auth.user?.isAdminApp) {
    try {
      await fetch(`${getApiBaseUrl()}/api/auth/logout`, {
        method: "POST",
        credentials: "include",
        headers: {
          Authorization: `Bearer ${auth.accessToken ?? ""}`,
        },
      });
    } catch {
      // Best-effort token revocation
    }
    clearAuthSession();
    throw new ApiError(
      403,
      "هذا التطبيق مخصص لإدارة تقنية المعلومات فقط — لا يُسمح بدخول حسابات الموظفين.",
      "ADMIN_APP_REQUIRED",
    );
  }

  saveAuthSession(auth);
  return auth;
}

export async function logoutAdminWeb(): Promise<void> {
  const current = getAuthSession();
  try {
    if (current?.accessToken) {
      await fetch(`${getApiBaseUrl()}/api/auth/logout`, {
        method: "POST",
        credentials: "include",
        headers: {
          Authorization: `Bearer ${current.accessToken}`,
        },
      });
    }
  } finally {
    clearAuthSession();
  }
}

export async function downloadReportFile(
  reportCode: string,
  format: 1 | 2 | 3,
  filters: Record<string, unknown> = {},
): Promise<{ blob: Blob; fileName: string }> {
  const session = getAuthSession();
  const resp = await fetch(
    `${getApiBaseUrl()}/api/reports/${encodeURIComponent(reportCode)}/generate?format=${format}`,
    {
      method: "POST",
      credentials: "include",
      headers: {
        "Content-Type": "application/json",
        ...(session?.accessToken ? { Authorization: `Bearer ${session.accessToken}` } : {}),
      },
      body: JSON.stringify(filters),
    },
  );

  if (!resp.ok) {
    throw await parseErrorResponse(resp);
  }

  const blob = await resp.blob();
  const ext = format === 1 ? "pdf" : format === 2 ? "xlsx" : format === 3 ? "zpl" : "docx";
  const cd = resp.headers.get("content-disposition") ?? "";
  const match = /filename\*?=(?:UTF-8'')?["']?([^;"'\n]+)/i.exec(cd);
  const fileName = match?.[1] ? decodeURIComponent(match[1]) : `${reportCode}.${ext}`;

  return { blob, fileName };
}

export async function fetchPreviewImageBlob(path: string, body: unknown): Promise<Blob> {
  const session = getAuthSession();
  const resp = await fetch(`${getApiBaseUrl()}${path}`, {
    method: "POST",
    credentials: "include",
    headers: {
      "Content-Type": "application/json",
      ...(session?.accessToken ? { Authorization: `Bearer ${session.accessToken}` } : {}),
    },
    body: JSON.stringify(body),
  });
  if (!resp.ok) {
    throw await parseErrorResponse(resp);
  }
  return resp.blob();
}

export async function downloadAuthorizedBlob(
  path: string,
  fallbackFileName: string,
): Promise<void> {
  const session = getAuthSession();
  const resp = await fetch(`${getApiBaseUrl()}${path}`, {
    credentials: "include",
    headers: session?.accessToken ? { Authorization: `Bearer ${session.accessToken}` } : {},
  });
  if (!resp.ok) {
    throw await parseErrorResponse(resp);
  }
  const blob = await resp.blob();
  const cd = resp.headers.get("content-disposition") ?? "";
  const match = /filename\*?=(?:UTF-8'')?["']?([^;"'\n]+)/i.exec(cd);
  const fileName = match?.[1] ? decodeURIComponent(match[1]) : fallbackFileName;

  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}
