/**
 * For tests: an address of an API that is not there. No test server can get this port, because the
 * system only gives out higher ones. The port of a server that a test has closed is not safe:
 * another test that runs at the same time may get it.
 */
export const missingApi = "http://127.0.0.1:2";
