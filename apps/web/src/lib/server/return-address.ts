/**
 * Where `next` in the address of `/log-in` leads after logging in, as agreed in
 * specs/002-accounts/contracts/web.md. Anyone can write a link with `next`, so it is used only when
 * it is a path of this website. Any other one leads to the home page.
 */
export function readReturnAddress({ searchParams }: URL): string {
  const next = searchParams.get("next");
  if (!next) return "/account";
  // Browsers read "\" like "/", and leave out some control characters.
  if (!/^\/(?!\/)[^\\#\p{Cc}]*$/u.test(next)) return "/";

  // As a browser reads it: "/..//example.net" becomes "//example.net", which is another website.
  const address = URL.parse(next, "http://localhost");
  if (!address || address.pathname.startsWith("//")) return "/";
  return address.pathname + address.search;
}
