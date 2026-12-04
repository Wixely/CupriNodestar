using System.Diagnostics;
using CupriNet.Alembic;
using CupriNet.Alembic.BouncyCastle;
using CupriNet.Rites;

// Every operation below is REACHED and its result printed. That matters: a probe that only referenced the types would
// prove nothing, because TrimMode=full would strip the unreached ones and the link would succeed for the wrong reason.
// If this publishes, the trimmer kept the code paths; if it also runs, the primitives work under wasm.
//
// Since CupriNet 0.9.0 the suite is a different one: ML-KEM-1024 with X25519 for the handshake, a Seal that is
// ML-DSA-87 and Ed25519 together, AES-256-GCM, SHA-384. The lattice code is much larger and much newer than what this
// probe first measured, so it is timed as well as run: "does it work in wasm" now has a "and how long does a visit's
// handshake take" attached to it.

var suite = new BouncyCastleSuite();
Console.WriteLine($"suite={suite.Name} secure={suite.IsSecure}");

static double Millis(int repeats, Action action)
{
    action(); // once, untimed: the first call pays for one-off table setup
    var clock = Stopwatch.StartNew();
    for (var i = 0; i < repeats; i++) action();
    return clock.Elapsed.TotalMilliseconds / repeats;
}

var message = "the pilgrim attends the shrine"u8.ToArray();

// Identity: the Seal a Pilgrim mints per visit, and signs the handshake hash with.
var seal = suite.GenerateSeal();
var signer = suite.CreateSigner(seal.PrivateKey);
var signature = signer.Sign(message);
var verified = suite.Verifier.Verify(message, signature, seal.PublicKey);
var tampered = (byte[])signature.Clone();
tampered[^1] ^= 1;
Console.WriteLine($"seal={suite.CompositeSeal.Name} key={seal.PublicKey.Length}B signature={signature.Length}B verify={verified} tampered={suite.Verifier.Verify(message, tampered, seal.PublicKey)}");
Console.WriteLine($"  keygen {Millis(3, () => suite.GenerateSeal()):0.0} ms  sign {Millis(5, () => signer.Sign(message)):0.0} ms  verify {Millis(5, () => suite.Verifier.Verify(message, signature, seal.PublicKey)):0.0} ms");

// Key exchange: both halves of the handshake.
var kem = suite.Kem;
var kemPair = kem.Generate();
var (ciphertext, sent) = kem.Encapsulate(kemPair.EncapsulationKey);
var received = kem.Decapsulate(kemPair.DecapsulationKey, ciphertext);
Console.WriteLine($"ml-kem-1024 key={kemPair.EncapsulationKey.Length}B ciphertext={ciphertext.Length}B agree={sent.AsSpan().SequenceEqual(received)}");
Console.WriteLine($"  keygen {Millis(5, () => kem.Generate()):0.0} ms  encapsulate {Millis(5, () => kem.Encapsulate(kemPair.EncapsulationKey)):0.0} ms  decapsulate {Millis(5, () => kem.Decapsulate(kemPair.DecapsulationKey, ciphertext)):0.0} ms");

var dh = suite.Agreement;
var a = dh.Generate();
var b = dh.Generate();
Console.WriteLine($"x25519 agree={dh.Agree(a.PrivateKey, b.PublicKey).AsSpan().SequenceEqual(dh.Agree(b.PrivateKey, a.PublicKey))}");
Console.WriteLine($"  keygen {Millis(5, () => dh.Generate()):0.0} ms  agree {Millis(5, () => dh.Agree(a.PrivateKey, b.PublicKey)):0.0} ms");

// Hash + KDF: what turns handshake output into session keys.
var digest = suite.Hash.Sha384(message);
var digest512 = suite.Hash.Sha512(message);
var derived = suite.Kdf.DeriveKey(digest, salt: digest512.AsSpan(0, 32), info: "nodestar-probe"u8, length: 32);
Console.WriteLine($"sha384={digest.Length}B sha512={digest512.Length}B hkdf={derived.Length}B");

// The AEAD every frame after the handshake is sealed with. Timed on a rite-sized payload, because this is the one
// that runs for the whole visit rather than once at the start.
var aead = suite.Aead;
var key = suite.Hash.Sha512(message).AsSpan(0, 32).ToArray();
var nonce = new byte[12];
var page = new byte[64 * 1024];
var sealedPage = aead.Seal(key, nonce, page, "ad"u8);
var opened = aead.Open(key, nonce, sealedPage, "ad"u8);
sealedPage[0] ^= 1;
Console.WriteLine($"aead={aead.GetType().Name} roundtrip={opened is not null && opened.Length == page.Length} tampered={aead.Open(key, nonce, sealedPage, "ad"u8) is not null}");
Console.WriteLine($"  seal 64 KiB {Millis(5, () => aead.Seal(key, nonce, page, "ad"u8)):0.0} ms  seal 64 B {Millis(200, () => aead.Seal(key, nonce, page.AsSpan(0, 64), "ad"u8)) * 1000:0} us");

// Since CupriNet 0.10.0 the suite picks its AES by what the CPU offers, and wasm offers nothing: the name above
// must be the constant-time cipher. Checked rather than read off the log, because the table-based one it replaces
// would pass every other line here.
if (aead is not ConstantTimeAes256Gcm)
    throw new InvalidOperationException($"the suite picked {aead.GetType().Name} in wasm, which is not constant-time");

// A rite codec round-trip: the frame format the browser client must encode and decode.
var frame = new AuspiceFrame { Kind = AuspiceFrameKind.Snapshot, Topic = "overlay", Payload = digest };
var encoded = AuspiceCodec.Encode(frame);
var decoded = AuspiceCodec.Decode(encoded);
Console.WriteLine($"auspice roundtrip kind={decoded.Kind} topic={decoded.Topic} bytes={encoded.Length}");

var request = OracleRequest.Get("/index.html");
var oracleBytes = OracleCodec.EncodeRequest(request);
Console.WriteLine($"oracle request encoded bytes={oracleBytes.Length}");

Console.WriteLine("PROBE OK");
