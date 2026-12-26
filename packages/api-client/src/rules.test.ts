import { expect, it, onTestFinished, vi } from "vite-plus/test";

// The security policy of our pages blocks it, and a blocked try is an error in the browser.
it("makes and uses the rules without creating code", async () => {
  const create = vi.fn<() => void>();
  vi.stubGlobal("Function", create);
  onTestFinished(() => void vi.unstubAllGlobals());

  const { zSignUpRequest } = await import("./rules.ts");

  expect(zSignUpRequest.safeParse({}).success).toBe(false);
  expect(create).not.toHaveBeenCalled();
});
