export function accountError(status, problem) {
  const fields = {};
  if (problem && typeof problem.errors === "object" && problem.errors !== null) {
    for (const [key, value] of Object.entries(problem.errors)) {
      if (Array.isArray(value)) fields[key.toLowerCase()] = value.filter(item => typeof item === "string");
    }

  }

  return {
    fields,
    unconfirmed: status === 403 && problem?.code === "email_not_confirmed",
    message: status === 403 && problem?.code === "email_not_confirmed" ? "Confirm your email address before signing in."
      : status === 429 ? "Too many requests. Try again later."
      : status === 401 ? "Sign-in failed. Check your credentials or contact the operator."
        : status === 403 ? "This operation is not available."
          : status === 400 ? "Check the details and try again."
            : "Unable to complete the request. Try again.",
  };
}

export function normalizeFailure(error) {
  if (error && typeof error === "object" && typeof error.message === "string"
      && typeof error.fields === "object" && error.fields !== null && typeof error.unconfirmed === "boolean") {
    return error;
  }
  return accountError(0, null);
}

export function recoveryPath(kind) {
  return kind === "reset-password" ? "/forgot-password"
    : kind === "confirm-email-change" ? "/change-email" : "/resend-confirmation";
}
