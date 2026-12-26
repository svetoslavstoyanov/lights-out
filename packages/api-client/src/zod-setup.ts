import { z } from "zod";

// To be faster, Zod tries to create code while it runs. Our security policy blocks that, and the
// browser reports each try. Import this before any rule, because a rule tries it when it is made.
z.config({ jitless: true });
