// Test-process TLS transport for Windows sandboxes without a Schannel user credential.
import { readFileSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { request } from "node:https";

const ca = readFileSync("D:/ContextIndex-dev-keys/cloud-local/localhost-cert.pem");
const server = createServer((incoming, outgoing) => {
  const upstream = request({
    hostname: "127.0.0.1", port: 8790, ca, method: incoming.method, path: incoming.url,
    headers: { ...incoming.headers, host: "127.0.0.1:8790" },
  }, response => {
    outgoing.writeHead(response.statusCode, response.headers);
    response.pipe(outgoing);
  });
  upstream.on("error", () => { outgoing.writeHead(502); outgoing.end(); });
  incoming.on("aborted", () => upstream.destroy());
  incoming.pipe(upstream);
});
server.listen(0, "127.0.0.1", () => writeFileSync(process.argv[2], String(server.address().port)));
