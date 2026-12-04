# Probes

Throwaway projects that answer one question each, and are **not part of the product build** — nothing in
`Nodestar.slnx` references them. They exist because the browser client rests on assumptions that are cheap to test now
and expensive to discover later.

Each publishes for `browser-wasm` via **NativeAOT-LLVM** under `TrimMode=full`, and each **runs** rather than merely
linking. Trimming is left on deliberately: an untrimmed pass would hide reflection the trimmer breaks later and pass
for the wrong reason.

| Probe | Question | Answer |
|---|---|---|
| `WasmCrypto` | Does BouncyCastle survive the toolchain? | Yes — 680 KB gzipped on CupriNet 0.9.0 (418 KB before its lattice code) |
| `WasmClient` | Does `CupriNet.Hosting`'s Pilgrim path? | Yes — 594 KB gzipped |
| `WasmRender` | Does CupriFace, alongside all of it? | Yes — 4.5 MB gzipped |

## Running one

```bash
dotnet publish probe/WasmRender/WasmRender.csproj -c Release
```

Then run the published program under the Emscripten `node` that ships with the `wasm-tools` workload:

```bash
cd probe/WasmRender/bin/Release/net10.0/browser-wasm/publish
"$(dotnet --list-sdks >/dev/null; echo /c/Program\ Files/dotnet)/packs/Microsoft.NET.Runtime.Emscripten.3.1.56.Node.win-x64/10.0.10/tools/bin/node.exe" \
  --experimental-global-webcrypto WasmRender.js
```

Two notes on that command, both of which cost time to work out:

- **`--experimental-global-webcrypto`** — Node 18 has no global `crypto.subtle`, which the .NET runtime's bootstrap
  wants. A browser has it; this is a Node-only wrinkle and says nothing about our code.
- **`DotNetJsApi` is off** in these projects. With it on, the native module is wired to a loader script and stops
  being standalone, so it cannot be run directly. A real client will want that interop layer — this is a property of
  the probes, not a recommendation.

## What they are careful about

**Reaching the code.** `TrimMode=full` removes what it can prove unreachable, so a probe that merely *referenced*
types would link successfully and prove nothing. Every result is printed. `WasmClient` goes further: the Pilgrim calls
sit behind `if (args.Length > 99)` — never executed, because a browser has no sockets, but the trimmer cannot fold a
runtime condition away, so the path is genuinely compiled and trimmed.

**Touching the framebuffer.** `WasmRender` reads a pixel back after painting and checks it is the colour the
stylesheet asked for, then PNG-encodes the surface. A render that "succeeds" without producing pixels would be a
false pass.

## What `WasmCrypto` measured on CupriNet 0.9.0

0.9.0 replaced the suite: ML-KEM-1024 with X25519 for the handshake, a Seal that is ML-DSA-87 and Ed25519 together,
AES-256-GCM. The probe was rewritten to run and time each of them, under the workload's Node on a desktop CPU:

```
seal=Ed25519+ML-DSA-87 key=2624B signature=4691B verify=True tampered=False
  keygen 0.6 ms  sign 2.0 ms  verify 0.6 ms
ml-kem-1024 key=1568B ciphertext=1568B agree=True
  keygen 0.2 ms  encapsulate 0.2 ms  decapsulate 0.4 ms
x25519 agree=True
  keygen 0.1 ms  agree 0.1 ms
aead=Aes256GcmAead roundtrip=True tampered=False
  seal 64 KiB 1.0 ms
```

So a visit's handshake costs the browser a few milliseconds of public-key work, and the cipher is not a bottleneck
at rite sizes. These are one run on one machine, at `-O1`, and say nothing about a phone.

## The cipher since CupriNet 0.10.0

WebAssembly exposes no AES instructions, so the AES-GCM measured above was BouncyCastle's table-based fallback,
which leaks a key through cache timing. Since 0.10.0 the suite picks a constant-time managed cipher wherever the
CPU's AES cannot be reached, and the probe now fails if wasm gets anything else:

```
aead=ConstantTimeAes256Gcm roundtrip=True tampered=False
  seal 64 KiB 2.5 ms  seal 64 B 12 us
```

That is two and a half times the table code's 1.0 ms for 64 KiB: the price of not leaking. One run, one machine.

## What they do not answer

Speed, beyond the above. Compilation and size are settled; **handshake latency and time-to-first-paint on a mid-range phone are not**,
and the probes use `-O1` rather than the `-O3` + `wasm-opt` a shipping bundle would.
