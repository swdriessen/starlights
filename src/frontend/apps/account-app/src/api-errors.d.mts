export function accountError(status: number, problem: unknown): {
  fields: Record<string, string[]>;
  unconfirmed: boolean;
  message: string;
};
export function normalizeFailure(error: unknown): ReturnType<typeof accountError>;
export function recoveryPath(kind: string): string;
