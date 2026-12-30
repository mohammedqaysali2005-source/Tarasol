export function reportClientError(error: unknown, context: Record<string, unknown> = {}): void {
  const message = error instanceof Error ? error.message : String(error ?? "Unknown error");
  console.error("[Tarasol Admin]", message, context);
}
