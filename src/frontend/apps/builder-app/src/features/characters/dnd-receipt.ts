/**
 * A failed follow-up read cannot turn an already accepted generic mutation
 * into a rejection. Keep the operation unconfirmed so receipt retry is safe.
 */
export async function confirmAcceptedDndRead<T extends { revision: number; dnd: unknown }>(
  acceptedRevision: number, read: () => Promise<T>,
): Promise<T & { acceptedRevision: number }> {
  let current: T;
  try {
    current = await read();
  } catch {
    throw new Error("The edit was accepted, but its DND snapshot could not be confirmed.");
  }
  if (!current.dnd || current.revision < acceptedRevision)
    throw new Error("The accepted edit could not be correlated with the DND snapshot.");
  return { ...current, acceptedRevision };
}
