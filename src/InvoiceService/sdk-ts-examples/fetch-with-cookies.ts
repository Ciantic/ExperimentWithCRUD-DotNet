// Node's fetch has no cookie jar, so the identity cookie issued by login has to
// be captured and replayed on the following requests.
const cookies = new Map<string, string>();

export const fetchWithCookies: typeof globalThis.fetch = async (input, init) => {
  const headers = new Headers(init?.headers);
  if (cookies.size > 0) {
    headers.set(
      "Cookie",
      [...cookies].map(([name, value]) => `${name}=${value}`).join("; "),
    );
  }

  const response = await globalThis.fetch(input, { ...init, headers });

  for (const setCookie of response.headers.getSetCookie()) {
    const [pair = ""] = setCookie.split(";");
    const separator = pair.indexOf("=");
    if (separator <= 0) {
      continue;
    }

    const name = pair.slice(0, separator);
    const value = pair.slice(separator + 1);
    if (value.length === 0) {
      cookies.delete(name);
    } else {
      cookies.set(name, value);
    }
  }

  return response;
};
