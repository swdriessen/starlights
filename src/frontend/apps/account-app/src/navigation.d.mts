export function safeReturn(input: string | null, origin: string): string;
export function readLinkAndScrub(
  location: Pick<Location, "hash" | "pathname" | "search">,
  history: Pick<History, "state" | "replaceState">,
): { userId: string; token: string; email: string };
