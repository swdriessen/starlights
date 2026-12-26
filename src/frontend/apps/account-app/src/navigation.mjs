export function safeReturn(input, origin) {
  const fallback = "/builder/";
  if (!input || /[\u0000-\u001f\u007f\\]/.test(input) || /%(?![0-9a-f]{2})/i.test(input)) return fallback;
  if (input.startsWith("//")) return fallback;
  try {
    const url = new URL(input, origin);
    if (url.origin !== origin || url.username || url.password) return fallback;
    if (!input.startsWith("/") && !/^https?:\/\//i.test(input)) return fallback;
    const rawPath = input.replace(/^https?:\/\/[^/??#]*/i, "").split(/[?#]/, 1)[0];
    if (/%(?:2e|2f|5c|25|0[0-9a-f]|1[0-9a-f]|7f)/i.test(rawPath)
      || /(?:^|\/)\.{1,2}(?:\/|$)/.test(rawPath)
      || /%(?:5c|0[0-9a-f]|1[0-9a-f]|7f)/i.test(url.search)) return fallback;
    if (url.pathname !== "/" && url.pathname !== "/builder" && !url.pathname.startsWith("/builder/")) return fallback;
    return (url.pathname === "/builder" ? "/builder/" : url.pathname) + url.search;
  } catch {
    return fallback;
  }
}

export function readLinkAndScrub(location, history) {
  const parameters = new URLSearchParams(location.hash.slice(1));
  const result = {
    userId: parameters.get("userId") ?? "",
    token: parameters.get("token") ?? "",
    email: parameters.get("email") ?? "",
  };
  history.replaceState(history.state, "", location.pathname + location.search);
  return result;
}
