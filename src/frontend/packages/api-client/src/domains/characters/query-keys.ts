/**
 * Hierarchical query key factory for the characters domain.
 *
 * The prefix structure enables surgical or broad invalidation:
 *  - invalidate all character data:           characterQueryKeys.all()
 *  - invalidate all detail data for one char: characterQueryKeys.detail(id)
 */
export const characterQueryKeys = {
  all: () => ["characters"] as const,

  // List queries
  list: () => ["characters", "list"] as const,
  portraitOptions: () => ["characters", "portrait-options"] as const,

  // Single character — parent key for all sub-resources
  details: () => ["characters", "detail"] as const,
  detail: (id: string) => ["characters", "detail", id] as const,

};
