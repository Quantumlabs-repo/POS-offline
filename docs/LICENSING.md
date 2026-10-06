# YourPOS — Offline Licensing Architecture

Status: Phase 0 design (documentation only). Owner: Licensing Architecture subagent.
Governing spec: `CLAUDE.md` §21–25, §29. Shared baseline: Phase 0 baseline (license modes, restricted-mode lists, paths).
Decisions applied: Phase 0 D1–D17, review fixes R1–R22, owner decisions U1–U9 and the V1 finalization U10–U14 (§6.2 classifies the new hardware, draft and cost-correction commands) — see `ROADMAP.md`.
Related docs: `ARCHITECTURE.md` (pipeline, layering), `SECURITY.md` (DPAPI for DB credentials, ACL policy, installer privileges), `DATABASE.md` (`LicenseInformation` table), `BACKUP-RESTORE.md` (restore flow), `DEPLOYMENT.md` (installer steps), `DESIGN-SYSTEM.md` (license screens and banners).

---

## 1. Goals and Non-Goals

### 1.1 Goals

1. **Yearly, device-bound, fully offline license.** No network call is ever made for licensing, at install, at renewal, or at runtime.
2. **Only the owner can mint licenses.** The customer application contains only Ed25519 *public* keys. Nobody can produce a valid license without the owner's private key.
3. **One license, one machine.** A license file copied to another PC does not work there.
4. **Practical resistance to clock rollback.** Setting the Windows clock back, restoring an older database, or deleting one state file does not quietly extend a license.
5. **Never hold data hostage.** Expiry, invalid licenses and suspected tampering never delete or hide business data. Reading, reporting, export and backup keep working (§24).
6. **Low false-positive rate, with a recovery path for each one.** Changing hardware, reinstalling Windows, DST, NTP corrections, a dead CMOS battery or an accidental future date must each have an offline recovery that the owner can issue.
7. **Testability.** All time, hardware and storage inputs sit behind interfaces. The core evaluator is a pure function.

### 1.2 Non-Goals (stated honestly)

This is **practical commercial protection, not unbreakable DRM** (§23). Fully offline licensing on a machine the customer controls cannot be made bypass-proof. In particular it **cannot stop**:

- **Binary patching.** A skilled attacker can patch `YourPOS.Licensing.dll` or the pipeline behavior to always return `Full`, or replace the embedded public key with their own. .NET IL is easy to decompile. Strong naming does not prevent this, and neither does Authenticode signing, because Windows does not enforce it for loaded assemblies.
- **A local administrator** who studies the implementation. Admins can read the DPAPI LocalMachine secrets, rewrite every marker, and re-seed state with arbitrary values.
- **Full VM or disk snapshot rollback.** Reverting a whole VM snapshot restores the markers, the registry and the DB together. That is indistinguishable from time never having passed.
- **Cloned virtual machines** whose hypervisor preserves the SMBIOS UUID and disk serials.
- **A compromised owner private key.** Offline customers accept forged licenses until they install an app update that revokes the key.

The design goal is to make bypassing **cost more effort and skill than renewing the license**. Every step of the design must also stay reliable for honest customers.

Explicitly out of scope for V1: an online activation server, telemetry, revocation lists that require connectivity, hardware dongles/TPM attestation, and a privileged Windows service. A privileged service is listed as optional future hardening in §16.

---

## 2. Cryptography

### 2.1 Algorithm: Ed25519 (RFC 8032, pure Ed25519, no prehash)

- It is modern and deterministic: signing needs no RNG, so there is no nonce-reuse failure mode.
- Keys and signatures are small (32-byte public key, 64-byte signature). The keys are easy to embed and the license files stay short.
- It has no parameter choices that could be misconfigured.

**No custom cryptography.** We only compose standard primitives: Ed25519, SHA-256, HMAC-SHA256, DPAPI, and PBES2 for key-at-rest.

### 2.2 Library: BouncyCastle.Cryptography (NuGet `BouncyCastle.Cryptography`, MIT)

Chosen because:

| Criterion | BouncyCastle.Cryptography | NSec.Cryptography | Built-in .NET 10 |
|---|---|---|---|
| Ed25519 verify | Yes (`Ed25519Signer`, `Ed25519PublicKeyParameters`) | Yes | **No** built-in Ed25519 in `System.Security.Cryptography` |
| Native dependency | **None** (pure managed) | libsodium native binary per RID | n/a |
| Deployment risk | Nothing extra to ship; works on any Windows x64/ARM64 | Native DLL must match RID; AV/installer friction; another binary to patch/replace | n/a |
| Maintenance | Long-lived, actively maintained, widely audited | Well-designed but small maintainer base | n/a |
| Encrypted PKCS#8 for owner key | Supported | Limited | n/a |

Performance does not matter here: we verify a handful of signatures at startup, and BouncyCastle's managed implementation is far faster than needed. NSec/libsodium adds a native binary to the customer install with no benefit. **Decision: BouncyCastle.Cryptography in both `YourPOS.Licensing` (verify only) and `tools/YourPOS.LicenseManager` (sign).** Pin the version. Track advisories through Dependabot or the `dotnet list package --vulnerable` check in CI.

If a future .NET release ships a first-party Ed25519 API, we may switch after a compatibility test proves byte-identical verification. The wire format stays standard Ed25519, so no license re-issue is needed.

### 2.3 Domain separation

Every signed artifact is signed over `ASCII(context) || 0x00 || payloadBytes`. Each artifact type has its own context string:

| Artifact | Context string |
|---|---|
| License | `YourPOS/license/v1` |
| Clock-reset token (§7.9) | `YourPOS/clock-reset/v1` |

Because of this, a signature on one artifact type can never be replayed as another.

### 2.4 Key IDs, trusted key ring, rotation

- Key IDs have the form `ypk-YYYY-NN`, for example `ypk-2026-01`.
- `YourPOS.Licensing` embeds a **compiled-in** trusted key ring (a C# constant table, never a config file, because config is writable):

  | kid | public key (32 bytes, base64) | status | notAfterIssuedAt |
  |---|---|---|---|
  | `ypk-2026-01` | *(generated in Phase 15)* | Active | — |

  - `Active`: accepted.
  - `Retired`: accepted only if `payload.issuedAt <= notAfterIssuedAt`. Licenses already issued keep working until they expire.
  - `Revoked`: always rejected (`Invalid(UnknownOrRevokedKey)`).
- The SHA-256 fingerprint of each public key is recorded in this document and in the owner's ledger when the key is generated. A unit test asserts the embedded bytes match that fingerprint, which catches accidental edits.

**Planned rotation** (for example every 2–3 years, or when replacing the owner machine):

1. Generate the new key in LicenseManager. It is recorded in the ledger and not yet used for signing.
2. Ship an app update whose key ring contains **both** keys, the new one `Active`.
3. After the update has reached the customer base (the owner tracks each customer's app version in the registry), LicenseManager switches its default signing key.
4. Mark the old key `Retired` in a later app update, with `notAfterIssuedAt` set to the switch date.

**Emergency rotation** (private key compromise):

1. Mark the key `Revoked` in an app update. Add the new key.
2. The owner re-issues licenses for every active customer from the registry (bulk re-sign).
3. Residual risk: a customer who never installs the update keeps accepting forged licenses. This is stated in §15.

---

## 3. License File Format

### 3.1 Files and extensions

| Artifact | Extension | Location on customer PC |
|---|---|---|
| License | `.yplic` | `%ProgramData%\YourPOS\license\license.yplic` (active) and `license.pending.yplic` (staging, §8.3) |
| Device request | `.ypreq` | Generated on demand; saved wherever the user chooses |
| Clock-reset token | `.ypreset` | Consumed on import; not kept |

The maximum accepted file size is **64 KiB**. Larger files are rejected before parsing.

### 3.2 Envelope (what is on disk)

The file is UTF-8 JSON (BOM tolerated on read, never written):

```json
{
  "format": "yourpos-license",
  "v": 1,
  "kid": "ypk-2026-01",
  "payload": "<base64url, no padding, of the exact payload bytes>",
  "sig": "<base64url, no padding, of the 64-byte Ed25519 signature>"
}
```

**Exactly what is signed:**

```
message = ASCII("YourPOS/license/v1") || 0x00 || payloadBytes
sig     = Ed25519.Sign(privateKey[kid], message)
```

`payloadBytes` are the bytes obtained by base64url-decoding `payload`. **The verifier never re-serializes JSON.** It verifies the signature over the raw bytes and only then parses them. This is the signed-opaque-blob approach (the same idea as JWS). It removes the whole class of canonicalization bugs, because whitespace, key order and number formatting in the payload can't change what is verified.

The envelope fields are not signed, so the verifier cross-checks them:

- `format` must equal `yourpos-license`.
- `v` must equal `payload.formatVersion`.
- `kid` must equal `payload.keyId`.

A mismatch gives `Invalid(Malformed)`. `kid` sits outside the payload only so the verifier can select the right key before decoding.

### 3.3 Payload (signed), format version 1

The LicenseManager **produces** the payload deterministically. This makes ledger hashes and test vectors reproducible; verification does not depend on it:

- UTF-8, no BOM, no insignificant whitespace.
- Properties appear in exactly the order listed below.
- Optional properties are **omitted** when absent (never `null`).
- Timestamps are UTC, second precision, in the format `yyyy-MM-ddTHH:mm:ssZ`.
- Integers are plain JSON numbers. There are no floats anywhere.
- Strings use minimal JSON escaping, with non-ASCII emitted as raw UTF-8.

| # | Field | Type | Req | Meaning / validation |
|---|---|---|---|---|
| 1 | `formatVersion` | int | ✓ | `1`. Unknown → `Invalid(UnsupportedFormat)` |
| 2 | `licenseId` | uuid (UUIDv7) | ✓ | Unique per issued license (§21 License ID) |
| 3 | `keyId` | string | ✓ | Must equal envelope `kid` |
| 4 | `customer` | object `{id: uuid, name: string}` | ✓ | §21 Customer; `id` is the owner-registry customer id |
| 5 | `business` | string (1–200 chars) | ✓ | §21 Business; displayed in UI and printed nowhere else |
| 6 | `device` | object | ✓ | §21 Device ID + binding data (§4) |
| 6a | `device.deviceId` | string `YPD-XXXX-XXXX-XXXX-XXXX` | ✓ | Display/lookup id; **not** used for matching |
| 6b | `device.fingerprintVersion` | int | ✓ | `1` |
| 6c | `device.signals` | object `{mg,su,bb,vs,ds}` → base64url(16 bytes) | ✓ (≥2 present) | Salted signal hashes (§4.2). Absent key = signal unavailable at request time |
| 7 | `issuedAt` | timestamp | ✓ | §21 Issued At; also a **trusted-time floor** (§7.3) |
| 8 | `validFrom` | timestamp | ✓ | §21 Valid From; normally equal to `issuedAt` |
| 9 | `expiresAt` | timestamp | ✓ | §21 Expires At; must be > `validFrom` |
| 10 | `edition` | string | ✓ | §21 Edition; V1 recognizes `standard` only. Unknown → `Invalid(UnsupportedEdition)` ("update YourPOS") |
| 11 | `allowedCheckoutCount` | int | ✓ | §21; V1 issues `1`; verifier requires `>= 1` |
| 12 | `warningDays` | int 0–90 | ✓ | Warning window before expiry (default 30) |
| 13 | `graceDays` | int 0–30 | ✓ | Grace period after expiry (default 14) |
| 14 | `supersedes` | uuid | opt | `licenseId` this license replaces (renewal / rebind); informational |
| 15 | `ext` | object | opt | Reserved for forward-compatible additions; ignored by v1 verifiers |

§21's **Signature** field is the envelope `sig`.

**Strict parsing rules for the verifier:**

- Reject duplicate properties. Use `System.Text.Json` with duplicate-property rejection enabled, or a `JsonDocument` pre-pass that checks for duplicates.
- Reject unknown top-level properties other than `ext`.
- Reject any missing required property, wrong type, or out-of-range value (`Invalid(Malformed)`).

**Edition defaults** live in LicenseManager: `standard` → 365-day term, `warningDays` = 30, `graceDays` = 14. The values are copied into each license, so changing a default never alters licenses already issued.

**Expiry convention:** the owner picks an expiry *date* in LicenseManager. It is converted to `expiresAt` as **00:00 of the following day in the customer's time zone**, expressed in UTC, using the time zone stored in the owner registry. The UI shows that date as "valid through".

### 3.4 Example (FAKE — invalid signature, fake keys, for illustration only)

Decoded payload (as produced by LicenseManager, shown here on one line exactly as signed):

```json
{"formatVersion":1,"licenseId":"0192f3a4-7b1c-7d2e-9a10-3c4d5e6f7a8b","keyId":"ypk-2026-01","customer":{"id":"0192f3a0-1111-7aaa-8bbb-000000000001","name":"Example Trading Co."},"business":"Example Mini Market","device":{"deviceId":"YPD-7K3M-Q9TX-4HRB-2WNC","fingerprintVersion":1,"signals":{"mg":"voLwd9QEeL9fi8Wy_DCOUA","su":"WwQDbkZnvxQeFchP4nClrw","bb":"qwRxQT-DfY8i4F2n0dShEw","vs":"T09-lo5kxKfYyq9PNMiKCQ","ds":"VBlXrzy6CIA0ud8tV2hE9A"}},"issuedAt":"2026-09-29T10:15:00Z","validFrom":"2026-09-29T10:15:00Z","expiresAt":"2027-09-29T21:00:00Z","edition":"standard","allowedCheckoutCount":1,"warningDays":30,"graceDays":14}
```

`license.yplic` on disk:

```json
{
  "format": "yourpos-license",
  "v": 1,
  "kid": "ypk-2026-01",
  "payload": "eyJmb3JtYXRWZXJzaW9uIjoxLCJsaWNlbnNlSWQiOiIwMTkyZjNhNC03YjFjLTdkMmUtOWExMC0zYzRkNWU2ZjdhOGIiLCJrZXlJZCI6Inlway0yMDI2LTAxIiwiY3VzdG9tZXIiOnsiaWQiOiIwMTkyZjNhMC0xMTExLTdhYWEtOGJiYi0wMDAwMDAwMDAwMDEiLCJuYW1lIjoiRXhhbXBsZSBUcmFkaW5nIENvLiJ9LCJidXNpbmVzcyI6IkV4YW1wbGUgTWluaSBNYXJrZXQiLCJkZXZpY2UiOnsiZGV2aWNlSWQiOiJZUEQtN0szTS1ROVRYLTRIUkItMldOQyIsImZpbmdlcnByaW50VmVyc2lvbiI6MSwic2lnbmFscyI6eyJtZyI6InZvTHdkOVFFZUw5Zmk4V3lfRENPVUEiLCJzdSI6Ild3UURia1pudnhRZUZjaFA0bkNscnciLCJiYiI6InF3UnhRVC1EZlk4aTRGMm4wZFNoRXciLCJ2cyI6IlQwOS1sbzVreEtmWXlxOVBOTWlLQ1EiLCJkcyI6IlZCbFhyenk2Q0lBMHVkOHRWMmhFOUEifX0sImlzc3VlZEF0IjoiMjAyNi0wOS0yOVQxMDoxNTowMFoiLCJ2YWxpZEZyb20iOiIyMDI2LTA5LTI5VDEwOjE1OjAwWiIsImV4cGlyZXNBdCI6IjIwMjctMDktMjlUMjE6MDA6MDBaIiwiZWRpdGlvbiI6InN0YW5kYXJkIiwiYWxsb3dlZENoZWNrb3V0Q291bnQiOjEsIndhcm5pbmdEYXlzIjozMCwiZ3JhY2VEYXlzIjoxNH0",
  "sig": "64yQ1q4InfKfIHauYJjxeUt6XTZkyOOGBYGyrPBv5J9fiauwfxs0ds7jeU91BuaLyBCqLg1JJQsFhEZVbBUqBw"
}
```

The `sig` value above is random bytes, so this file must fail with `Invalid(BadSignature)`. In Phase 15, real **test vectors** are generated with a test-only key that lives in the test project, never the production key. They are committed under `tests/.../Licensing/Vectors/`.

---

## 4. Device Fingerprint

### 4.1 Signals (fingerprintVersion 1)

All signals are readable by a **standard user** without WMI, which is slow and sometimes broken on customer PCs.

| Key | Signal | Source | Anchor? | Survives |
|---|---|---|---|---|
| `mg` | Windows MachineGuid | `HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid` (64-bit view) | no | Hardware changes; **not** Windows reinstall |
| `su` | SMBIOS system UUID | `GetSystemFirmwareTable('RSMB')`, SMBIOS type 1 | **yes** | Windows reinstall, disk swap; **not** motherboard swap |
| `bb` | Baseboard serial number | Same SMBIOS table, type 2 | **yes** | Windows reinstall, disk swap; **not** motherboard swap |
| `vs` | System volume serial | `GetVolumeInformationW` on `%SystemDrive%\` | no | Hardware changes (same volume); **not** reformat |
| `ds` | System physical disk serial | `IOCTL_STORAGE_QUERY_PROPERTY` (StorageDeviceProperty) on the disk hosting `%SystemDrive%`, opened with zero access rights | no | Windows reinstall; **not** disk replacement |

**CPU ID is deliberately excluded.** `Win32_Processor.ProcessorId` / CPUID returns a family/model/stepping signature, not a serial number. Identical CPU models share it, so it adds no entropy, and it breaks on CPU upgrades.

**Junk-value filter.** A signal counts as *unavailable* if, after normalization, it is empty, all zeros, all `F`s, or on a denylist. The denylist includes values such as `To be filled by O.E.M.`, `Default string`, `None`, `System Serial Number`, `0123456789`, and `03000200-0400-0500-0006-000700080009`. It is maintained as a unit-tested constant.

**Normalization:** trim, then uppercase invariant, then remove whitespace and dashes. For `su`, the value is formatted as a canonical GUID string from the raw 16 bytes, with SMBIOS 2.6+ byte order.

### 4.2 Hashing (privacy)

```
h_k = first 16 bytes of HMAC-SHA256(key = ASCII("YourPOS/device-signal/v1"), data = ASCII(k) || 0x00 || UTF8(normalized_value))
```

- The HMAC key is a fixed, public product constant. It is not a secret, and it doesn't need to be. Its purpose is to **domain-separate** the hashes, so YourPOS hashes cannot be correlated with other software's hardware IDs or with rainbow tables of raw MachineGuids.
- Raw signal values never leave the machine, never appear in a request code, and are **never logged**. Logs may contain only the signal key and whether it matched.

`deviceId` is computed as `"YPD-" + groupsOf4(Crockford-Base32(SHA-256(concat of present h_k in key order mg,su,bb,vs,ds))[0..16])`. It is a human-friendly label for support calls and registry lookups. **Matching never uses deviceId.**

### 4.3 Matching rule (tolerance to hardware changes)

Let `L` be the signals present in the license and `C` the signals collected now. Let `M` be the signals in both `L` and `C` whose hashes are equal.

**A device matches if and only if both of these hold:**

1. **Quorum:** `|M| >= min(3, |L|)`.
2. **Anchor:** at least one of `su` or `bb` is in `M`. This rule is **waived** only if neither `su` nor `bb` is present in `L` (junk SMBIOS). LicenseManager warns the owner when it issues such a license.

LicenseManager refuses to issue a license when `|L| < 2`.

| Scenario | Changed | Result |
|---|---|---|
| Windows reinstall, same disk (reformat) | mg, vs | 3 remain incl. anchors → **match** |
| Motherboard replacement | su, bb | 3 remain but no anchor → **rebind** |
| Disk replacement + fresh Windows | mg, vs, ds | 2 remain → **rebind** |
| RAM/GPU/CPU/NIC change | none | **match** |
| Disk moved into a different PC | su, bb | no anchor → **rebind** (prevents "move the disk" sharing) |
| Disk image cloned to another PC | su, bb, ds | **no match** |
| VM cloned with identical SMBIOS UUID + virtual disk serial | none | **match** (residual risk, §15) |

If the device matches but `|M| < |L|` (partial drift), the license screen shows a non-blocking note to users with `license.manage`: *"Some hardware has changed. Consider requesting an updated license at your next renewal."* A structured log event records the non-matching keys only. The next renewal request carries fresh signals, so drift heals itself.

### 4.4 Device request code

Any user can generate a request **pre-login** from the activation screen, or from Settings → License. It contains no secrets.

Request payload (JSON, UTF-8):

```json
{"type":"yourpos-device-request","v":1,"requestId":"<uuidv7>","createdAt":"<utc>","appVersion":"1.0.0",
 "fingerprintVersion":1,"deviceId":"YPD-....","signals":{"mg":"..","su":"..","bb":"..","vs":"..","ds":".."},
 "machineName":"SHOP-PC","currentLicenseId":"<uuid, if any>","trustedTime":"<utc>","wallTime":"<utc>"}
```

- **Text form** (for WhatsApp/email/SMS): `YPRQ1.` + base64url(json) + `.` + base64url(first 4 bytes of SHA-256(json)). The checksum catches truncated or garbled copy/paste. Typical length is about 450 characters. The screen offers **Copy code** and **Save .ypreq file**.
- The screen shows the user exactly what is sent: machine name, device ID, app version. `machineName` is the only plain-text identifying value, and it is included to help the owner identify the PC. `trustedTime` and `wallTime` let the owner spot clock problems when issuing.
- Requests are **unsigned**, because the customer has no key. The owner therefore treats request contents as untrusted input: LicenseManager validates the structure, the checksum and field lengths.

### 4.5 Re-binding flow

1. Hardware change fails §4.3, and the app enters `Invalid(DeviceMismatch)`. The restricted allow-list applies, so data remains viewable (§6).
2. The license screen explains: *"This license belongs to a different computer (or this computer's hardware changed). Send the request code below to your YourPOS provider."*
3. The owner opens the customer in LicenseManager → **Replace device binding**. The new request is matched to the existing customer by `currentLicenseId`, or manually by the owner. LicenseManager issues a **new license**:
   - new `licenseId`
   - `supersedes` set to the old id
   - **same `expiresAt`**, so rebinding never extends the term
   - new signals
4. The ledger records the old device binding as `Replaced`. There is no online revocation, so the old license file still verifies on the old hardware if that hardware is still running. The owner registry records this, and repeated rebinds for one customer are visible to the owner as a business signal (§11.4).
5. The customer imports the new license (§8).

---

## 5. Validation Flow and Result States

### 5.1 Inputs and outputs

`LicenseEvaluator.Evaluate(LicenseEvaluationInput) → LicenseEvaluation` is a **pure function**. It does no I/O and never reads the clock itself. Its inputs are:

- parsed license (or a load/parse failure)
- verification result
- current device signals
- trusted-time state (§7)
- wall-clock now
- in-session monotonic data
- DB timestamp hint

`LicenseStateService` gathers the inputs, calls the evaluator, and persists trusted time; the Infrastructure `LicenseStateAdapter` publishes the result to the rest of the app through Application's `ILicenseState` (D4, §10.2).

### 5.2 Exact step order (§22)

```
 1. Load License        read license.yplic (fallback: license.pending.yplic if active is unreadable/invalid and pending is valid)
                        missing OR zero-length (the installer pre-creates empty files, §8.2) → Invalid(NoLicense)
                        >64KiB/unparseable envelope → Invalid(Malformed)
 2. Verify Signature    kid known & not revoked (Retired: issuedAt <= notAfterIssuedAt) else Invalid(UnknownOrRevokedKey)
                        Ed25519 verify(context||0x00||payloadBytes) else Invalid(BadSignature)
                        strict-parse payload; envelope cross-checks; formatVersion/edition supported
                        else Invalid(Malformed | UnsupportedFormat | UnsupportedEdition)
 3. Verify Device       collect signals (IDeviceSignalSource), apply §4.3 → else Invalid(DeviceMismatch)
 4. Read Anti-Rollback  read all markers (§7.4), verify HMAC, combine → trustedTime
                        no valid marker but some present-and-invalid → Restricted(StateTampered)
                        all missing → re-seed (§7.5)
                        floor = max(trustedTime, license.issuedAt, buildTimestamp, dbHint*)   (*§7.7)
 5. Validate Clock      if wallNow < floor − tolerance(10 min) → Restricted(ClockRollback)
                        effectiveNow = max(wallNow, floor)
                        if wallNow > trustedTime + 60 days → forward-jump quarantine (§7.8)
 6. Validate Expiration using effectiveNow:
                        effectiveNow < validFrom − 10 min           → Invalid(NotYetValid)
                        effectiveNow < expiresAt − warningDays      → Full
                        effectiveNow < expiresAt                    → Warning
                        effectiveNow < expiresAt + graceDays        → Grace
                        otherwise                                   → Restricted(Expired)
 7. Decide Mode         precedence: Invalid(*) > Restricted(StateTampered) > Restricted(ClockRollback) > expiry result
 8. Persist & Publish   if mode is not ClockRollback/StateTampered and not quarantined:
                          markers ← max(existing, effectiveNow)  (never lower)
                        publish LicenseSnapshot (Infrastructure adapter → ILicenseState); adapter upserts
                        LicenseInformation row (display only); audit mode transitions
```

Steps 1–3 do not depend on the DB, so the license is evaluated even if PostgreSQL is down. Only the `dbHint` (step 4) and the `LicenseInformation`/audit writes (step 8) need the DB. If the DB is unavailable, they are skipped, and the hint is re-applied on the next evaluation once the DB is reachable.

### 5.3 Result states

| Mode | Function | UI | Enforcement |
|---|---|---|---|
| **Full** | Everything | Expiry date on License screen | none |
| **Warning** | Everything | Dismissible daily banner for Owner/Manager showing days left; cashiers see it in the final 7 days | none |
| **Grace** | Everything | Persistent, non-dismissible banner for all users: *"License expired on {date}. Full access ends {grace end}."* | none |
| **Restricted** | Allow-list only (§6) | Persistent banner with reason and next step; blocked actions show a clear message + link to License screen | pipeline gate |
| **Invalid** | Same allow-list as Restricted | Activation/license screen with reason and request code | pipeline gate |

**Reason codes** travel in `LicenseSnapshot.Reason`, and the UI maps each one to plain-language text plus the fix:

- Invalid: `NoLicense`, `Malformed`, `BadSignature`, `UnknownOrRevokedKey`, `UnsupportedFormat`, `UnsupportedEdition`, `DeviceMismatch`, `NotYetValid`
- Restricted: `Expired`, `ClockRollback`, `StateTampered`

**Defaults, fixed in the license:** `warningDays = 30`, `graceDays = 14`. **Clock tolerances, compiled-in constants:** backward tolerance **10 minutes**, forward-jump quarantine **60 days**.

### 5.4 Re-evaluation cadence

The evaluator runs:

- at startup, before the login screen
- every **5 minutes** (timer)
- immediately after a license import or clock-reset token
- immediately when the in-session jump detector fires (§7.6)

Evaluation is cheap: the fingerprint is cached for the process lifetime and re-collected only at startup and on import.

---

## 6. Restricted-Mode Enforcement

### 6.1 Where the gate sits

The gate is the **`LicensePolicyBehavior`** step in the Application command pipeline:

```
Validation → Authorization → License policy → Unit of work → Handler → Audit
```

This matches the baseline. The behavior depends only on `ILicenseState`, which is defined in `YourPOS.Application`. Domain knows nothing about licensing (§5 of CLAUDE.md).

- **Queries** are always allowed in every mode. The license policy step is a no-op for them.
- **Commands** are allowed when `ILicenseState.Current.Mode ∈ {Full, Warning, Grace}`. Otherwise (Restricted **or** Invalid, D7) the command must be on the restricted allow-list below. If it isn't, the command fails with a typed `LicenseRestrictedError` (the "License failure" category, §33), which the UI renders as a friendly message.
- **Per-command clock check.** Before deciding, the behavior calls `ClockJumpDetector.Check()` (§7.6), which costs O(1) and does no I/O. A backward clock jump therefore takes effect on the very next command, not only on the next 5-minute timer tick.
- **Fail-closed for writes:** a command that is not explicitly classified is **blocked** in Restricted/Invalid. An architecture test asserts that every command type appears in the policy table (`RestrictedModePolicy`, `ARCHITECTURE.md` §9.3) as either `AllowedInRestricted` or `BlockedInRestricted`, so new commands cannot slip through unclassified.
- The **UI reflects state but is not the enforcement point.** ViewModels read `ILicenseState` to disable buttons and show banners. Bypassing the UI still hits the pipeline gate.
- Scheduled/background work (the scheduled and session-close backups) goes through the same dispatcher under `SystemPrincipal` (`ARCHITECTURE.md` §9.2, R5) and is gated the same way; `CreateBackupCommand` is on the allow-list, so system backups keep running in Restricted and Invalid (as `backup.create`).
- **System writes** made by licensing itself are not user commands and are not gated. These are the `LicenseInformation` upsert and the license/audit events.

### 6.2 Policy table (maps to the baseline, as amended by D5–D7, D9, D12, the Phase 0 review fixes R1, R9–R12, and the owner decisions U1, U4, U5, U10–U14)

This table classifies **every command** in `ARCHITECTURE.md` §3 (and every command named in `SECURITY.md` and `BACKUP-RESTORE.md`). `RestrictedModePolicy` is generated from it, and an architecture test asserts the two sets of command names are identical (`ARCHITECTURE.md` §2.3). Queries are never gated (§6.1). "Allow"/"Block" applies to both Restricted and Invalid (D7).

| Module | Command | Permission / declaration | Restricted & Invalid | Note |
|---|---|---|---|---|
| Identity | `LoginCommand` | anonymous | **Allow** | Login is always possible so the Owner can renew (D5) |
| Identity | `LogoutCommand` | authenticated | **Allow** | |
| Identity | `LockSessionCommand`, `UnlockSessionCommand` | authenticated | **Allow** | |
| Identity | `ChangeOwnPasswordCommand` | authenticated | **Allow** | |
| Identity | `ChangeOwnLanguageCommand` | authenticated | **Allow** | U1. Personal UI preference only |
| Identity | `RecoverOwnerPasswordCommand` | anonymous | **Allow** | Owner recovery-code flow |
| Identity | `RegenerateRecoveryCodeCommand` | `settings.manage` (Owner), step-up | **Allow** | Security hygiene (R9) |
| Identity | `RequestOverrideCommand` | authenticated (approver credentials in the payload) | **Allow** | R1. Writes only the in-memory grant, the approver's lockout counters and the audit row. Required by every allowed command that needs step-up or override |
| Identity | `CreateInitialOwnerCommand` | anonymous, zero users | **Allow** | Otherwise a fresh install in `Invalid(NoLicense)` could never be set up |
| Identity | `ResetUserPasswordCommand`, `UnlockUserCommand`, `DisableUserCommand` | `users.manage` (+ step-up) | **Allow** | D6 (`SECURITY.md` §7.3) |
| Identity | `EnableUserCommand`, `CreateUserCommand`, `UpdateUserCommand` | `users.manage` | **Block** | D6, R9 (the former single activate/deactivate command was split into Disable/Enable) |
| Identity | `UpdateRolePermissionsCommand` | `roles.manage` | **Block** | D7 |
| Licensing | `InstallInitialLicenseCommand` | anonymous, zero users (R11) | **Allow** | First-run activation |
| Licensing | `InstallLicenseCommand` | `license.manage` + step-up | **Allow** | Renewal path (D5) |
| Licensing | `RequestClockResetCommand` | `license.manage` | **Allow** | R10; audited `license.clock_reset_requested` |
| Licensing | `ApplyClockResetTokenCommand`, `ConfirmSystemDateCommand` | `license.manage` | **Allow** | |
| Backup | `CreateBackupCommand` | `backup.create`, `[SystemOperation]` | **Allow** | §24; manual, scheduled and session-close (R5) |
| Backup | `ValidateBackupCommand` | `backup.create` | **Allow** | R9; read-only check (test restore in a scratch DB) |
| Backup | `RestoreBackupCommand` | `backup.restore` + step-up | **Block** | §6.3 (D7) |
| Backup | `DiscardPreviousDatabaseCommand` | `backup.restore` + step-up | **Block** | Destructive; nothing is lost by waiting |
| Reporting | `ExportReportCommand` | `data.export` (+ step-up) | **Allow** | §24; R9 |
| Diagnostics | `RunIntegrityCheckCommand` | `reports.view` | **Allow** | Read-only; writes only its audit row |
| Cash | `CloseCashSessionCommand` | `cash.session.close` | **Allow** | Only an already-open session; lets the drawer be reconciled |
| Cash | `OpenCashSessionCommand` | `cash.session.open` | **Block** | |
| Cash | `RecordCashMovementCommand` | `cash.movement.create` | **Block** | |
| Cash | `OpenDrawerCommand` | `cash.drawer.open` (Cashier via override) | **Allow** | U5/U11. Requires a reason code (`OTHER` requires a note). Moves no money and writes only the `cash_drawer.opened` audit row; the drawer must be counted to close a shift. Usable only while the cash drawer is Enabled (U10): otherwise it returns `Hardware.CashDrawerDisabled` in every mode |
| Cash | `TriggerCashDrawerCommand` | authenticated | **Allow** | U10. Automatic post-commit opening after a committed cash sale or cash refund, only while the drawer is Enabled; once per document. Moves no money and writes no audit row. Allowed so a document committed just before a mode change still opens the drawer; no new cash document can be committed in Restricted/Invalid (`CompleteSaleCommand`, `ProcessReturnCommand` are blocked) |
| Settings | `UpdateMachineSettingsCommand` | `settings.device.manage` | **Allow** | D12/D7: keeps printing, the drawer and backups working. Includes Settings → Hardware (U10); rejects drawer `ThroughReceiptPrinter` with the printer disabled (`Hardware.DrawerRequiresPrinter`) |
| Settings | `TestPrintCommand` | `settings.device.manage` | **Allow** | U10 diagnostics; only while the printer is Enabled; not audited; no DB write |
| Settings | `TestCashDrawerCommand` | `settings.device.manage` | **Allow** | U10 diagnostics; only while the drawer is Enabled; writes only the `cash_drawer.opened` audit row (`HARDWARE_TEST`) |
| Settings | `UpdateStoreProfileCommand`, `UpdateCurrencySettingsCommand`, `UpdateTaxSettingsCommand`, `UpdateReceiptSettingsCommand`, `UpdateInventoryDefaultsCommand`, `UpdateSecuritySettingsCommand` | `settings.manage` | **Block** | D7 |
| Sales | `PrintReceiptCommand` (first print and Retry print) | authenticated | **Allow** | R9. Only DB write is the audit row on a retry. Printer disabled (U10): returns `Hardware.PrinterDisabled` without side effects |
| Sales | `ReprintReceiptCommand` | `sales.receipt.reprint` | **Allow** | D7. Customers may need proof of past purchases; only an audit row. Printer disabled (U10): returns `Hardware.PrinterDisabled` without side effects |
| Sales | `VoidCartCommand` | authenticated | **Allow** | U13. **Own cart only** (logout, switch user, own draft from a closed shift). Deletes the checkout draft and writes the `cart.voided` audit row; no financial effect. Needed so a user can log out if the mode changed mid-cart |
| Sales | `VoidCheckoutDraftCommand` | `sales.draft.void` (Cashier via override) | **Allow** | U13. Voids **another user's** draft; writes `cart.voided` (`draftOwnerId`, `approverId?`); financially neutral |
| Sales | `ClearCartCommand` | authenticated | **Allow** | U4/U12. Deletes the current user's own checkout draft ("Cancel sale"); on a non-empty cart writes the `cart.cancelled` audit row in the same transaction (metadata per `SECURITY.md` §13.1; an empty cart writes nothing); no financial effect |
| Sales | `SaveCheckoutDraftCommand` | `sales.create` | **Allow** | U4. Saving the crash-recovery draft is harmless: it has no number and no stock, cash or financial effect, and completing it is blocked. Keeping it allowed means a cart in progress when the mode changes is not lost |
| Sales | `CompleteSaleCommand` | `sales.create` | **Block** | The draft is kept (U4) and can be completed once the license is Full/Warning/Grace again |
| Returns | `PrintReturnReceiptCommand` (first print and Retry print) | authenticated | **Allow** | R9. Only DB write is the audit row on a retry. Printer disabled (U10): returns `Hardware.PrinterDisabled` without side effects |
| Returns | `ProcessReturnCommand` | `returns.create` | **Block** | |
| Purchasing | `ReceivePurchaseCommand` | `purchases.create` | **Block** | |
| Inventory | `AdjustStockCommand` | `inventory.adjust` | **Block** | |
| Inventory | `RebuildInventoryCacheCommand` | `inventory.reconcile` | **Block** | R12 |
| Inventory | `CorrectAverageCostCommand` | `inventory.cost.correct` (Owner) + step-up | **Block** | U14. Changes the cost basis of future sales and profit; not override-eligible |
| Catalog | `CreateProductCommand`, `UpdateProductCommand`, `ChangeProductPriceCommand`, `SetProductActiveCommand`, `AddBarcodeCommand`, `RemoveBarcodeCommand` | `products.manage` | **Block** | |
| Catalog | `CreateCategoryCommand`, `UpdateCategoryCommand`, `SetCategoryActiveCommand` | `categories.manage` | **Block** | |
| Partners | `CreateCustomerCommand`, `UpdateCustomerCommand` | `customers.manage` | **Block** | D7 |
| Partners | `CreateSupplierCommand`, `UpdateSupplierCommand`, `SetSupplierActiveCommand` | `suppliers.manage` | **Block** | D7 |
| Expenses | `CreateExpenseCommand` | `expenses.create` | **Block** | |
| Expenses | `VoidExpenseCommand` | `expenses.void` | **Block** | D9 |
| Expenses | `CreateExpenseCategoryCommand`, `UpdateExpenseCategoryCommand`, `SetExpenseCategoryActiveCommand` | `expenses.categories.manage` | **Block** | D7 |
| (any) | a command not listed here | — | **Block** | Fail-closed default; the architecture test fails first |

**Grant-path rule (R1).** Every command that is Allowed in Restricted and needs step-up re-authentication or a manager override (for example `InstallLicenseCommand`, `ResetUserPasswordCommand`, `DisableUserCommand`, `ExportReportCommand`, `ReprintReceiptCommand`, `OpenDrawerCommand` or `VoidCheckoutDraftCommand` for a Cashier via override) depends on `RequestOverrideCommand`, which is therefore Allowed. A policy unit test enumerates the Allowed commands whose declaration requires step-up or is override-eligible and asserts that the grant path (`RequestOverrideCommand`) is Allowed too.

Everything in the Restricted column also applies to `Invalid`, including first-run with `Invalid(NoLicense)`. On a fresh install there is no data yet, so the only useful actions are setup (§8.1) and license import.

### 6.3 Decision: `backup.restore` is BLOCKED in Restricted and Invalid

Justification:

1. **It is the most destructive write in the product.** It replaces all business data. Restricted mode exists to stop business writes, and restore is the largest one.
2. **It is a link in the main rollback-bypass chain.** Restoring an old DB, deleting the markers and setting the clock back is the strongest offline attack (§15). The DB timestamp hint (§7.7) is what defends against marker deletion, and an older DB lowers that hint. Blocking restore while in `ClockRollback`/`StateTampered`/`Expired` removes one step at exactly the moment someone is probing the protection.
3. **Nothing is lost by waiting.** Backups are never deleted by licensing. `backup.create` keeps working, including the automatic schedule. Every restricted state has an offline fix from the owner (a renewal, a rebind, or a clock-reset token), usually the same day. Once the license is Full/Warning/Grace again, restore is available immediately.
4. **Disaster recovery on new hardware** needs a rebind anyway (`DeviceMismatch`), so the owner is already involved; document numbering on the new machine is then recovered with the Owner's input (`BACKUP-RESTORE.md` §6a, §7.11).

Restore also never touches license files or markers: it never reads or writes `%ProgramData%\YourPOS\license` or `state` (D14, `BACKUP-RESTORE.md` §7). After a restore completes, the app forces a license re-evaluation immediately.

**Escape hatch for the owner:** a clock-reset token (§7.9) or a renewed license returns the machine to a non-restricted state, after which restore is available. There is **no** hidden "support override" password in the app.

---

## 7. Anti-Rollback (Trusted Time)

### 7.1 Concept

`trustedTime` is the latest UTC instant the application has credibly observed. It only moves forward, and the only exception is an owner-signed clock-reset token (§7.9). It lives **outside PostgreSQL**, so a DB restore cannot lower it (§23, baseline).

- **DST and time-zone changes are irrelevant.** Everything is compared in UTC (`DateTime.UtcNow` / `IClock.UtcNow`). DST changes local display only, never UTC.
- **Backward tolerance of 10 minutes** absorbs NTP/w32time step corrections and minor manual adjustments.

### 7.2 Marker record

Each marker stores the same logical record:

```
MarkerRecord v1 {
  u8    version = 1
  guid  installId            // generated at first run; ties markers to this install
  i64   trustedTimeUtcTicks
  i64   sequence              // incremented on every write
  guid  lastLicenseId         // informational
  guid? pendingResetNonce     // outstanding clock-reset challenge (§7.9)
  guid[] consumedResetTokens  // last 16 token ids
}
```

It is protected as follows:

```
blob   = Serialize(record)                     // fixed binary layout, little-endian
mac    = HMAC-SHA256(K_install, "YourPOS/marker/v1" || 0x00 || markerSlotId || blob)
stored = DPAPI.Protect(blob || mac, scope = LocalMachine, entropy = ASCII("YourPOS/marker/v1"))
```

`markerSlotId` binds each record to its storage location, so a copy of the file record pasted into the registry slot fails verification. `K_install` is a 32-byte random per-install secret. It is stored DPAPI-LocalMachine-protected with its own entropy in `%ProgramData%\YourPOS\state\install.key`.

### 7.3 Marker locations (three independent markers)

| Slot | Location | Notes |
|---|---|---|
| M1 | `%ProgramData%\YourPOS\state\trust.m1` | Primary |
| M2 | `HKLM\SOFTWARE\YourPOS\State` value `TrustMarker` (REG_BINARY, 64-bit view) | Survives deletion of the ProgramData folder |
| M3 | `%ProgramData%\YourPOS\license\trust.m3` | Different directory from M1, so clearing `state\` alone does not reset trust |

Two further "floors" are **not stored as markers** but always raise the effective trusted time:

- `license.issuedAt`, which is signed and so trustworthy
- the app build timestamp, embedded at compile time as an assembly attribute

Together these guarantee that the clock can never be set back to before the license was issued, even with every marker deleted.

### 7.4 Combining markers

1. Read M1–M3. Classify each one as `Valid` (DPAPI + HMAC OK, `installId` matches `install.key`), `Missing`, or `Invalid`. A marker file of **zero length**, and a registry value that is absent or zero-length, is `Missing`, not `Invalid` (R8): the installer pre-creates empty files (§8.2, `DEPLOYMENT.md` §5.6), and an empty slot carries no record to tamper with.
2. **At least one Valid:** `trustedTime = max(Valid.trustedTime)`. Rewrite any Missing/Invalid slots from the combined record (self-heal). Log a Warning. Write an `AuditLog` event `license.state_repaired` listing the affected slot ids. Mode is not affected.
3. **Zero Valid, at least one Invalid** (tampering, a copied file from another PC, or a deleted/replaced `install.key`): **`Restricted(StateTampered)`**. This is latched until a clock-reset token is applied (§7.9). The app does not auto-heal here, because this is the signature of an attempt to plant an older record.
4. **All Missing:** see §7.5.

### 7.5 First run vs. lost state

If all markers **and** `install.key` are missing (a zero-length `install.key` counts as missing, R8, so a freshly installed machine with only the installer's empty files takes the first-run path):

- **First run** (the DB has no `sales`/`audit_logs` rows, or the DB is not yet provisioned): create `install.key` and a new `installId`, then seed markers with `max(wallNow, buildTimestamp)`.
- **State lost on an installation with data:** re-seed with `max(wallNow, buildTimestamp, license.issuedAt, dbHint)`. Write `AuditLog` `license.state_reinitialized` and show a notice on the License screen. **This does not restrict by itself**, because a Windows profile reset, an overzealous cleanup tool or a partial reinstall are plausible honest causes. But if `wallNow < floor − tolerance`, step 5 still yields `ClockRollback`. So deleting markers only helps an attacker who *also* restores an older DB, and that restore is blocked in restricted modes (§6.3).

### 7.6 In-session clock-jump detection

`ClockJumpDetector` holds a baseline `(wall0 = IClock.UtcNow, mono0 = IMonotonicClock.ElapsedMs)`. `IMonotonicClock` is backed by `Environment.TickCount64` (GetTickCount64). It is monotonic, unaffected by wall-clock changes, and **keeps counting during sleep/hibernate**, so resuming a laptop is not a false positive. Phase 15 must verify this on real hardware.

On each check:

```
expectedWall = wall0 + (mono − mono0)
if wallNow < expectedWall − 10 min  → backward jump → Restricted(ClockRollback); re-evaluate now
if wallNow > expectedWall + 60 days → forward-jump quarantine (§7.8)
sessionTrusted = max(trustedTime, expectedWall)    // in-session trusted time advances with monotonic time even if the wall clock is frozen/rolled
```

When a small backward adjustment within tolerance is observed, the baseline is re-anchored, so NTP drift does not accumulate. The check runs on the 5-minute timer and on every gated command (§6.1).

### 7.7 Database timestamp hint (upper-bound hint only, never authoritative)

`dbHint` is the maximum of `sales.completed_at`, `stock_movements.occurred_at` and `audit_logs.occurred_at` (append-only tables; all set from the application clock, never a DB `now()` default, `DATABASE.md` §2.3). `YourPOS.Licensing` declares the port `IDbTimestampHint`; Infrastructure implements it with this query (D4).

- It can only **raise** the floor. It is never written *back* as trusted time on its own, never lowers anything, and never by itself moves the license to a *better* mode.
- A restored older DB produces a lower hint, which the `max()` discards. A restore therefore can **never lower** anti-rollback state.
- If `dbHint > wallNow + 10 min`, the DB contains records "from the future". This means the clock was set back, and it is caught by the normal step-5 comparison.
- The false-positive risk is a DB restored from a machine whose clock was wrong and far ahead. The recovery is a clock-reset token (§7.9). The token's `newTrustedTime` is persisted as a record of the reset, and the evaluator ignores `dbHint` values at or below the recorded `resetDbHintCeiling` carried in the token.

### 7.8 Forward-jump quarantine (accidental future dates)

If the clock is accidentally set years ahead, persisting that value would later look like a rollback when the user corrects it. To prevent this:

- If `wallNow > trustedTime + 60 days` (at startup) or a forward in-session jump of more than 60 days is detected, the evaluator **evaluates** with `wallNow`, so expiry still applies and there is no gain for an attacker, but **does not persist** the new trusted time.
- A user with `license.manage` sees: *"The system date is {date}, but YourPOS last ran on {date}. Is today's date correct?"*
  - **Confirm** persists the new value (legitimate case: a shop closed for more than 60 days).
  - **Fix clock** leaves the markers untouched.
- Cashiers see a banner asking them to call the manager. Sales remain allowed if the license is otherwise valid at `wallNow`.

### 7.9 Recovery: owner-signed clock-reset token

The token is used for:

- `StateTampered`
- `ClockRollback` caused by an **incorrect trusted time** (for example, an accidental future date confirmed by mistake, or a DB from a wrong-clock machine)
- confirmed false positives

If the customer's clock is simply wrong, the fix is to **correct the clock**. `ClockRollback` clears automatically on the next evaluation, with no latch.

Flow:

1. **Challenge.** On the License screen, a user with `license.manage` clicks "Request clock reset", which dispatches `RequestClockResetCommand` (audited `license.clock_reset_requested`, allowed in Restricted/Invalid). The app generates a random `nonce`, stores it as `pendingResetNonce` in all markers (for `StateTampered`, markers are rewritten with a fresh `install.key`, carrying `trustedTime` = floor and a `tampered` flag), and shows a **reset request code** (`YPRR1.` format, like §4.4). The code includes `deviceId`, signals, `nonce`, `trustedTime`, `wallTime`, `dbHint`, and the reason.
2. **Owner.** In LicenseManager the owner reviews the times. The tool highlights discrepancies, and the owner should phone the customer. The owner issues a token signed with context `YourPOS/clock-reset/v1`. The payload is `{tokenId, keyId, licenseId, device.signals, nonce, issuedAt (owner's real UTC now), newTrustedTime (= issuedAt), resetDbHintCeiling, validUntil (= issuedAt + 7 days)}`.
3. **Apply.** The app verifies, in order:
   - signature and key
   - device match (§4.3)
   - `nonce == pendingResetNonce`
   - `tokenId` not in `consumedResetTokens`
   - `wallNow` within `[issuedAt − 10 min, validUntil]`
   
   If all pass, it sets `trustedTime := newTrustedTime`. **This is the only operation that lowers trusted time.** It clears the nonce and tampered flag, records the `tokenId`, rewrites all three markers, writes `AuditLog` `license.clock_reset_applied`, and re-evaluates.
4. **Single use.** The nonce binds the token to one challenge, so replay is impossible without that exact outstanding nonce.

A renewed license does **not** reset trusted time. It only raises the floor through `issuedAt`. Renewal and clock reset are separate instruments.

### 7.10 Update cadence (writes)

Markers are written, always as `new = max(existing, candidate)`:

- at startup after a successful evaluation (step 8)
- every **5 minutes** while running
- after the commit of `CompleteSale`, `CloseCashSession` and `ProcessReturn`. These writes are post-commit, asynchronous, throttled to at most once per 60 s, and never block or fail the business transaction.
- after backup completion
- after license import
- on graceful shutdown

Markers are **not** written while the mode is `ClockRollback`/`StateTampered` or during forward-jump quarantine.

Write mechanics are covered in §8.3.

**Per-marker write failures** (for example an ACL problem or a locked file) are logged as Warning and never crash the app. If **all** writes fail for more than 24 h of runtime, the License screen shows a support notice.

---


### 7.11 Document-number high-water marks (owner ruling P2-1, 2026-10-05)

The trusted-time markers' storage also protects the **highest document number ever allocated** per type (`SALE`, `RETURN`, `PURCHASE`), so a restore can never reissue a number even when the replaced database cannot be read (`DATABASE.md` §6, `BACKUP-RESTORE.md` §6 step 7).

- **Record:** a separate record type in the same three locations (M1–M3, §7.3), with its own `markerSlotId`, HMAC-SHA256 under `K_install` and DPAPI-LocalMachine protection (§7.2); fields `{recordType: "docNumbers", sale, return, purchase, updatedAtUtc}`.
- **Monotonic:** written only as `new = max(existing, candidate)` per type; combined across the valid markers with `max`. A business restore never lowers it, and restore never writes to `state\` (D14) except through this same max-only path after recovery.
- **Advanced before commit:** `IDocumentNumberAllocator.NextAsync` advances the mark durably (write-through, flushed, all reachable locations) **before** the business transaction commits (`ARCHITECTURE.md` §5, §8.1). Unlike the trusted-time cadence (§7.10, post-commit, throttled), this write is synchronous and fail-closed: if no location can be written, the command fails and nothing is committed. A transaction that rolls back after the advance leaves the mark one ahead; in normal operation the number is simply allocated again (never issued twice), and after a recovery such numbers become explainable retired ranges (`RESTORE` or `DISASTER_RECOVERY`).
- **Unavailable mark (machine loss, tampering):** a missing or invalid record is treated like a missing marker (§7.5) and the event is logged and audited. A restore then never relies on the remaining sources alone: it runs the Owner-assisted **disaster numbering recovery** (`BACKUP-RESTORE.md` §6a), whose floor is `MAX(restored DB, highest backup-manifest watermark, readable replaced DB, Owner-entered last issued number)`; the retired gap uses reason `DISASTER_RECOVERY` and the recovery is audited as `document_numbering.disaster_recovered`. Afterwards the record is re-seeded max-only with the recovery floors.
- **Multi-terminal (future):** each terminal would hold only its own allocations; a LAN deployment needs a server-side mark. Out of V1.
- **Implementation:** the Application port `IDocumentNumberWatermark` and the allocator call are added in Phase 7 (first numbered document), the protected store in Phase 15 (§7 infrastructure), manifests and recovery in Phase 14.

## 8. Storage, DPAPI Scope and ACLs

### 8.1 DPAPI scope: LocalMachine (with explicit entropy)

The POS runs as a **standard user**, and possibly under **different Windows accounts** (owner vs. shop account). The installer runs as admin.

- **LocalMachine is chosen.** Every Windows account on the POS must see the same trusted time. It must also survive a Windows profile reset. CurrentUser scope would give each Windows account its own independent state, and deleting a profile would reset it, which is an easy bypass.
- **What LocalMachine does *not* give:** any process on the machine can call `Unprotect`. So DPAPI here provides **opacity and tamper-evidence against casual editing**: no plain-text date to edit in Notepad, and no way to forge an HMAC without writing code. It does not provide secrecy from a determined local attacker. This is accepted and documented in §15.
- DB credential protection is owned by `SECURITY.md`. This document does not prescribe that scope.
- DPAPI calls go through `System.Security.Cryptography.ProtectedData`, behind an `ISecretProtector` interface so tests can use a fake.

### 8.2 ACLs (set by the installer, which runs elevated)

The installer (`DEPLOYMENT.md`) creates the folders and **pre-creates the marker and license files**, so they are **owned by Administrators**. It then sets explicit, non-inherited ACLs:

| Path | SYSTEM, Administrators | BUILTIN\Users |
|---|---|---|
| `%ProgramData%\YourPOS\license\` (dir) | Full control | List, Read, **Create files**, Write attributes. **No Delete, no Delete-child, no Change permissions, no Take ownership** |
| `…\license\license.yplic`, `license.pending.yplic`, `trust.m3` | Full control | Read, **Write data** (overwrite in place). **No Delete** |
| `%ProgramData%\YourPOS\state\` (dir) + `trust.m1`, `install.key` | Full control | Same pattern as above |
| `HKLM\SOFTWARE\YourPOS\State` | Full control | Query value, Set value. **No Delete key, no WRITE_DAC** |

The `CREATOR OWNER` ACE is removed, so user-created files do not gain Full control for the user. In addition, an explicit **`OWNER RIGHTS`** (S-1-3-4) ACE granting only **Read and Write data** (no Delete, no `WRITE_DAC`, no `WRITE_OWNER`) is placed on the directories (inherited by files) and on each pre-created file. If a standard user re-creates a missing file, the user becomes its owner, and without this ACE the implicit owner rights (`READ_CONTROL` + `WRITE_DAC`) would let the user grant themselves Delete; with it, the owner's rights are limited to that ACE. Effect: a standard Windows user cannot simply delete the files from Explorer, because that requires elevation. Only an admin can. Setting a registry value to garbage remains possible, and the other markers cover that case.

Because users cannot delete files, the app **overwrites in place** (open existing, `FileShare.None`, write, `SetLength`, `Flush(true)`) rather than doing temp+rename. Torn writes are tolerated: a torn marker fails its HMAC, and self-heal restores it from the other two. For the license file:

1. Validate the new license fully in memory.
2. Write it to `license.pending.yplic` and flush.
3. Overwrite `license.yplic` and flush.

On load, if `license.yplic` is invalid but `license.pending.yplic` is valid **and** has an equal-or-later `expiresAt`, the pending file is used and copied over the active file.

If the app finds the files missing, for example after a manual admin deletion, it re-creates them. This works because Users have Create files on the directory.

### 8.3 What is *not* stored where

- **PostgreSQL** holds only the `LicenseInformation` display row and audit events. It is never read for licensing decisions except `dbHint`, which can only tighten them.
- **Logs** never contain raw signals, `K_install`, the full license file, request codes, or token contents. They may contain `licenseId`, `kid`, mode, reason and matched-signal keys.
- **Backups** (`pg_dump`) contain no licensing state beyond `LicenseInformation`. Restoring it has no licensing effect.

---

## 9. Installation, Activation and Renewal UX

UI screens follow `DESIGN-SYSTEM.md` and must get the mandatory Taste + Impeccable review.

### 9.1 First install / activation

1. The installer runs (elevated): it provisions PostgreSQL, creates `%ProgramData%\YourPOS\{license,state}` with the ACLs in §8.2, pre-creates the empty files, and creates `HKLM\SOFTWARE\YourPOS\State`.
2. **First launch** gives `Invalid(NoLicense)`, and the **Activation screen** is shown (pre-login, as part of the first-run setup wizard). It displays the Device ID and machine name, plus the buttons **Copy request code**, **Save request file** and **Import license…**.
3. The customer sends the request to the owner via WhatsApp, email or USB.
4. The owner uses LicenseManager: paste request → validate → create or select customer → choose edition/term → sign → self-verify → export `.yplic`.
5. The customer imports the file (file picker, drag-and-drop, or pasting the file text) with **`InstallInitialLicenseCommand`** (`[AllowAnonymous]`), the first step of the first-run setup wizard (`DEPLOYMENT.md` §7). Its handler takes the first-run setup advisory lock and rejects unless zero users exist (R11). After first run, licenses are installed only with **`InstallLicenseCommand`** (`license.manage`, Owner, step-up) (D5).
6. After a successful import, the wizard continues with store details and the Owner account (Security flow), and then the app starts normally.

### 9.2 Import validation (`InstallInitialLicenseCommand` / `InstallLicenseCommand` → `ILicenseImporter`)

The license is rejected, with a specific message and **no state change**, unless all of these hold:

1. Size ≤ 64 KiB, well-formed envelope, and signature valid with a known, non-revoked key.
2. Strict payload parse; supported `formatVersion`/`edition`.
3. Device matches this PC (§4.3). Otherwise: *"This license was issued for a different computer (Device ID {x})."*
4. `expiresAt > validFrom`, and the license is not already beyond its grace period at `effectiveNow`. Otherwise: *"This license has already expired."*
5. **Clock sanity:** `issuedAt ≤ wallNow + 10 min`. Otherwise: *"Your computer's date appears to be behind. Correct the date and try again."* The license is not persisted, which avoids planting an `issuedAt` floor ahead of a wrong clock.
6. **No downgrade:** if a currently valid license for this device exists, the new `expiresAt` must be ≥ the current `expiresAt`. Otherwise: *"This license is older than the installed one."*

On success:

1. Write the license (§8.2).
2. Update the markers: floor = `issuedAt`.
3. Re-evaluate.
4. Upsert `LicenseInformation`.
5. Write `AuditLog` `license.imported` with `{licenseId, supersedes, expiresAt, edition}`, and `license.mode_changed` if the mode changed.
6. Show a confirmation with the new "valid through" date.

### 9.3 Renewal

- Starting at the Warning window, the License screen (`license.view`) offers **Request renewal**. This generates a request code that includes `currentLicenseId`, so the owner gets fresh signals and the drift note heals itself.
- The owner uses **Generate renewal**:
  - new `licenseId`
  - `supersedes` set to the old id
  - `issuedAt = validFrom = now`
  - `expiresAt = max(old expiresAt, now) + term`, so early renewal loses no days
- The customer imports the file (§9.2). Renewal works in every mode, including Restricted and Invalid: login is always allowed, and `license.manage` is on the Restricted allow-list (D5). A forgotten Owner password is handled with the Owner recovery code (`SECURITY.md` §5.5).
- **Extend expiration** (§25) is a renewal with a custom `expiresAt`.

---

## 10. Project Structure and Boundaries

### 10.1 `src/YourPOS.Application` (contracts + gate)

- `Licensing/ILicenseState`: `LicenseSnapshot Current { get; }`, `event Changed`.
- `LicenseSnapshot`: `Mode`, `Reason`, `LicenseId`, `CustomerName`, `Business`, `Edition`, `ExpiresAt`, `GraceEndsAt`, `DaysRemaining`, `DeviceId`, `DeviceDrift`, `ForwardJumpPending`, `EvaluatedAt`.
- `LicenseMode { Full, Warning, Grace, Restricted, Invalid }` and `LicenseReason`.
- `RestrictedModePolicy` (the command classification table from §6.2) and `LicensePolicyBehavior` (the pipeline step) (`ARCHITECTURE.md` §9).
- Commands and queries (canonical names, `ARCHITECTURE.md` §3.12): `InstallInitialLicenseCommand` (`[AllowAnonymous]`; handler verifies zero users under the setup advisory lock, R11), `InstallLicenseCommand` (`license.manage` + step-up, D5), `RequestClockResetCommand`, `ApplyClockResetTokenCommand`, `ConfirmSystemDateCommand` (all `license.manage`), `GetDeviceRequestCodeQuery` and `GetLicenseStatusQuery` (anonymous, pre-login).
- Ports: `ILicenseImporter`, `IClockResetService`, `IClock`.

### 10.2 `src/YourPOS.Licensing` (verification only, net10.0, Windows implementations behind interfaces)

**References no other YourPOS project (D4)**, only the BCL, `System.Security.Cryptography.ProtectedData` and `BouncyCastle.Cryptography`. This lets `YourPOS.LicenseManager` reuse it for self-verification without pulling in business code. It declares its own minimal ports (`IWallClock`, `IMonotonicClock`, `IDbTimestampHint`, `IDeviceSignalSource`, `ITrustMarkerStore`, `ISecretProtector`) and exposes `LicenseStateService`, `LicenseImporter` and `ClockResetService` with Licensing-own result types.

**Infrastructure adapts it (D4):** `YourPOS.Infrastructure/Licensing/LicenseStateAdapter` implements Application's `ILicenseState`, `ILicenseImporter` and `IClockResetService` by calling `YourPOS.Licensing`, maps Licensing results to `LicenseSnapshot`, implements `IWallClock` over Application's `IClock` and `IDbTimestampHint` over the DB query (§7.7), upserts `LicenseInformation`, and writes the license audit events (§12).

| Folder | Contents |
|---|---|
| `Format/` | `LicenseEnvelope`, `LicensePayload`, `LicenseCodec` (strict parse), `DeviceRequestCodec`, `ClockResetTokenCodec`, `ClockResetRequestCodec`, payload **serializer** (shared with LicenseManager so both use one format definition; serialization is not signing) |
| `Crypto/` | `TrustedKeyRing` (embedded public keys), `Ed25519SignatureVerifier` (uses only `Ed25519PublicKeyParameters` + `Ed25519Signer.Init(false, …)`) |
| `Device/` | `IDeviceSignalSource`, `WindowsDeviceSignalSource` (`[SupportedOSPlatform("windows")]`), `SmbiosParser`, `SignalNormalizer`, `SignalHasher`, `DeviceMatcher` |
| `TrustedTime/` | `ITrustMarkerStore`, `FileTrustMarkerStore`, `RegistryTrustMarkerStore`, `MarkerCodec` (HMAC), `TrustedTimeService`, `ClockJumpDetector`, `InstallSecretStore` |
| `Protection/` | `ISecretProtector`, `DpapiSecretProtector` |
| `Evaluation/` | `LicenseEvaluator` (**pure**), `LicenseStateService`, `LicenseImporter`, `ClockResetService` (adapted to Application ports by Infrastructure) |

**Hard rule: no signing code paths in `YourPOS.Licensing`.** Enforced by an architecture test (NetArchTest or a Mono.Cecil IL scan over the built assembly) that fails if the assembly references any of:

- `Ed25519PrivateKeyParameters`
- `Ed25519KeyPairGenerator`
- `Ed25519Signer.Init(true, …)` call sites, or any `Sign`/`GenerateSignature` member
- `PrivateKeyFactory`
- `Pkcs8Generator`

The same test scans the Desktop publish output.

### 10.3 `tools/YourPOS.LicenseManager` (owner only, net10.0-windows WPF)

- References `YourPOS.Licensing` (for format types, the serializer, and **self-verification of every output**) and BouncyCastle (for signing).
- `Signing/Ed25519LicenseSigner`, `Keys/EncryptedKeyStore`, `Registry/` (customers/devices/issued), `Ledger/` (append-only audit), plus UI.
- A separate build/publish output. **It is not referenced by `YourPOS.Desktop` and not included in the installer.** A CI check asserts that the customer installer payload contains no `YourPOS.LicenseManager*` file and no `*.p8`, `*.pem`, `*.ypkey` or `registry.json`.

Test key material lives only in test projects and is labeled `TEST ONLY`. The production key ring must never contain a test kid. A unit test asserts that no `ypk-test-*` kid exists in `TrustedKeyRing` for Release builds.

---

## 11. LicenseManager Tool (§25)

### 11.1 Responsibilities

The tool covers these operations:

- Create customer; record business name, contact and time zone.
- Import a device request (`.ypreq` or text), which records the device fingerprint.
- Generate a new license.
- Generate a renewal or extend expiration.
- Replace device binding.
- Issue a clock-reset token.
- View license metadata and history.
- Export signed `.yplic`/`.ypreset` files.
- Generate a new signing key and manage rotation (§2.4).
- **Bulk re-issue** after a key rotation.

Every issued artifact is **verified with `YourPOS.Licensing` before export**, using the key ring the customer app will have. If verification fails, the artifact is never exported.

**Clock sanity on the owner machine:** before signing, the tool shows the current UTC time. It refuses to sign if now is earlier than the latest `issuedAt` in the ledger, which would mean the owner's own clock went backwards.

### 11.2 Private key protection

- **Generation:** created in LicenseManager with BouncyCastle's `Ed25519KeyPairGenerator`, seeded from `SecureRandom`, which uses the OS CSPRNG.
- **At rest:** an encrypted PKCS#8 `EncryptedPrivateKeyInfo` (PBES2: PBKDF2-HMAC-SHA256 with ≥ 600,000 iterations and a random salt, then AES-256-CBC), stored as PEM. It is additionally wrapped with **DPAPI CurrentUser** on the owner machine:
  - Path: `%APPDATA%\YourPOS.LicenseManager\keys\<kid>.p8.pem.dpapi`.
  - The file is only usable by the owner's Windows account on that machine, **and** needs the passphrase.
  - The passphrase must be at least 16 characters and is never stored.
- **Offline backup:** the plain (password-protected, not DPAPI-wrapped) `.p8.pem` goes on two offline media (for example encrypted USB drives kept in separate locations). Without this backup, losing the owner PC means no renewals are possible until a new key ships in an app update.
- **In use:** the key is decrypted only for the duration of a signing session. The tool re-prompts for the passphrase after 10 minutes idle. Key byte arrays are zeroed after use. This is best-effort in .NET.
- **Never:** in the repository, in the customer installer or app, in any database, in logs, in crash dumps sent anywhere, or on a cloud-synced folder. The tool warns if `%APPDATA%` is redirected to OneDrive.
- **`.gitignore` patterns** to add in Phase 1:

  ```
  *.p8
  *.p8.pem
  *.p8.pem.dpapi
  *.ypkey
  **/LicenseManagerData/
  **/licensing-keys/
  *.yplic
  *.ypreset
  *.ypreq
  !tests/**/Vectors/*.yplic
  ```

  A pre-commit/CI secret scan (gitleaks or similar) also flags `BEGIN ENCRYPTED PRIVATE KEY` / `BEGIN PRIVATE KEY`.

### 11.3 Owner registry (keep simple)

Plain files under `%APPDATA%\YourPOS.LicenseManager\data\`. This is deliberately **not** PostgreSQL or SQLite: the volume is tiny, the tool must be trivially backed up and moved, and CLAUDE.md forbids SQLite.

- `registry.json` holds customers (id, name, business, contact, time zone, notes), devices (deviceId, signals, machineName, first seen, status `Active|Replaced`), and licenses (licenseId, kid, customerId, deviceId, issuedAt, expiresAt, edition, supersedes, file SHA-256). It is written atomically (temp + rename) with the previous version kept as `.bak`.
- `issued/<licenseId>.yplic` and `issued/<tokenId>.ypreset` keep a copy of every artifact exactly as exported.
- `ledger.jsonl` is an **append-only audit log**, one JSON line per event: `KeyGenerated`, `CustomerCreated`, `LicenseIssued`, `RenewalIssued`, `DeviceReplaced`, `ClockResetIssued`, `KeyRotated`. Each line contains `prevHash` (the SHA-256 of the previous line), which gives tamper evidence. On startup the tool verifies the chain and warns if it is broken.
- The whole `data\` folder is backed up with the key backup. It contains customer PII, so it is encrypted at rest by the medium.

### 11.4 Business signals for the owner

The registry makes misuse patterns visible:

- repeated rebinds for one customer
- a clock-reset request whose `wallTime` is far behind `trustedTime`
- a request whose device already belongs to another customer

The tool highlights these. It does not auto-block; the decision stays with the owner.

---

## 12. Logging and Audit

**AuditLog events**, written as system entries in the customer DB and reported as §27 "License changed":

Event types use the `<entity>.<past_tense_action>` convention (`DATABASE.md` §3.10, `SECURITY.md` §13.1):

- `license.imported`
- `license.mode_changed` with from/to/reason
- `license.clock_rollback_suspected` with wall/trusted delta, rounded to minutes
- `license.state_repaired`
- `license.state_reinitialized`
- `license.state_tamper_detected`
- `license.clock_reset_requested` / `license.clock_reset_applied`
- `license.system_date_confirmed`

**Serilog** records the same events as structured logs, with no secrets (§8.3).

---

## 13. Testability

**Seams:**

- `IWallClock` (wall UTC; adapted from Application's `IClock`)
- `IMonotonicClock`
- `IDeviceSignalSource` (fake returns configurable signal sets)
- `ITrustMarkerStore` (in-memory fake per slot, with fault injection: missing / corrupt / throws)
- `ISecretProtector` (fake: identity + tag)
- `IDbTimestampHint`
- `TrustedKeyRing` built from a test key pair

`LicenseEvaluator` is pure, so tests of it are table-driven with no mocks.

**Required unit tests** (in `YourPOS.Application.Tests` for the policy table and in `tests/YourPOS.Licensing.Tests` for everything else, D4):

**Signature**
1. Valid test-vector license verifies, and the fields round-trip.
2. Flipping any single byte of the payload gives `BadSignature`.
3. Flipping any single byte of `sig` gives `BadSignature`.
4. Unknown kid, revoked kid, and retired kid with `issuedAt > notAfterIssuedAt` all give `UnknownOrRevokedKey`.
5. Envelope `kid` ≠ payload `keyId` gives `Malformed`.
6. Duplicate JSON property gives `Malformed`.
7. Oversize file is rejected before parse.
8. A clock-reset token presented as a license fails (domain separation), and vice versa.

**Device**
9. Wrong device gives `DeviceMismatch`.
10. Each scenario in the §4.3 table.
11. Junk SMBIOS values are treated as unavailable.
12. Anchor waiver applies only when the license has no anchors.

**Expiry**
13. Boundaries at `expiresAt − warningDays`, `expiresAt`, and `expiresAt + graceDays` (exact instant ±1 s) give Full / Warning / Grace / Restricted.
14. `NotYetValid`.
15. `warningDays = 0` and `graceDays = 0` behave correctly.

**Rollback**
16. `wallNow < trusted − 10 min` gives `ClockRollback`.
17. A backward move within 10 minutes is accepted and `effectiveNow` = trusted.
18. Fixing the clock clears `ClockRollback` without a token.
19. `issuedAt` floor with all markers missing.
20. In-session backward jump detected via the fake monotonic clock.
21. Sleep scenario (monotonic and wall both advance) is not flagged.
22. Forward jump over 60 days is not persisted until confirmed.

**Markers**
23. Max of valid markers is taken.
24. One corrupt marker self-heals and mode is unaffected.
25. A marker copied between slots fails HMAC (slot binding).
26. All present-but-invalid gives `StateTampered`, latched.
27. Missing `install.key` with markers present gives `StateTampered`.
28. All missing on first run initializes; all missing with DB data re-seeds using `dbHint`.
29. Writes are never lower than the existing value.
30. No writes while in `ClockRollback`.

**Restore**
31. Simulated DB restore (lower `dbHint`) leaves trusted time unchanged.
32. A higher `dbHint` than wall time gives `ClockRollback`.
33. Restore does not touch the marker stores (fake stores assert no writes from the restore path).

**Reset token**
34. Valid token lowers trusted time.
35. Wrong nonce, replayed `tokenId`, expired `validUntil`, and wrong device are each rejected.

**Import**
36. Each rejection rule in §9.2, including the downgrade rule and the clock-behind rule.
37. Pending-file fallback on a torn active file.
37a. `InstallInitialLicenseCommand` is rejected once any user exists (also under a concurrent `CreateInitialOwnerCommand`, R11).

**Empty files (R8)**
37b. A zero-length `license.yplic` (and zero-length pending file) gives `Invalid(NoLicense)`, not `Malformed`.
37c. Zero-length marker files and an absent/zero-length registry value are classified `Missing`, never `Invalid`.
37d. Zero-length `install.key` plus zero-length markers (the fresh-install state) takes the first-run seed path, not `StateTampered`.

**Policy**
38. Every command type is classified, and the classified set equals the §6.2 command list (architecture test).
38a. Grant-path rule (R1): every Allowed command that needs step-up or is override-eligible has `RequestOverrideCommand` Allowed too.
39. Each §6.2 row is allowed or blocked per mode.
40. Queries are never blocked.
41. The gate still blocks when the UI is bypassed (dispatch directly).

**Architecture**
42. `YourPOS.Licensing` contains no signing references and references no other YourPOS assembly (D4).
43. Embedded public key matches its recorded fingerprint.
44. No test kid in the Release key ring.

**Integration tests (Phase 15)** cover:

- the real DPAPI/registry/file stores on Windows CI with ACLs applied
- a real SMBIOS read
- a license import/restart cycle
- restore-then-restart leaving the license mode unchanged

---

## 14. Error Handling

- Every licensing failure maps to the "License failure" category (§33) with a user message and a next step. Stack traces are never shown to the user.
- Hardware-signal read failures degrade to "signal unavailable". They are never a crash, and the quorum rules decide the outcome.
- An exception inside `LicenseEvaluator`/`LicenseStateService` produces `Invalid(Malformed)` or keeps the **last published snapshot** if one exists within this session. It never produces `Full` by default. The error is logged.

---

## 15. Threat Model

| # | Attack | Mitigation | Residual risk |
|---|---|---|---|
| 1 | Edit license file (extend `expiresAt`, change device) | Ed25519 signature over raw payload bytes; strict parsing; envelope cross-checks | None without the private key |
| 2 | Forge a license with own key | Public keys compiled into the binary; unknown kid rejected | Requires binary patching (row 9) |
| 3 | Copy license to another PC | k-of-n device binding with hardware anchor | Cloned VMs with identical SMBIOS UUID/disk serials pass; physically identical-serial hardware is unrealistic |
| 4 | Move system disk to another PC | Anchor rule (`su`/`bb` must match) | Only one PC runs it at a time anyway |
| 5 | Set the clock back | `trustedTime` markers + `issuedAt` floor + build-time floor; 10-min tolerance; `effectiveNow = max(wall, trusted)` | An attacker who sets the clock back **before first ever launch** of a newly issued license gains nothing (floor = `issuedAt`) |
| 6 | Set the clock back mid-session | Monotonic jump detector checked on every command | None practical |
| 7 | Delete one or two markers | Max of the remaining valid markers + self-heal; ACLs block deletion by standard users | None |
| 8 | Delete all markers + `install.key` (admin) | Re-seed with `max(wall, build, issuedAt, dbHint)`; latest sale/audit timestamps catch rollback | **Admin deletes all state + restores an older DB (while licensed) + sets the clock back** defeats it, bounded below by `issuedAt`. Restore is blocked once restricted (§6.3). |
| 9 | Patch binaries / replace embedded key / NOP the policy behavior | Optional friction only: strong naming, Authenticode signing of binaries, an obfuscator (for example ConfuserEx-style or a commercial one) on `YourPOS.Licensing`, runtime self-hash check | **Cannot be prevented** on a customer-controlled machine. Accepted. The goal is that this costs more than a renewal. |
| 10 | Restore an old DB to regain days | Anti-rollback state is outside PostgreSQL; restore never lowers it; `LicenseInformation` is never authoritative | None |
| 11 | Edit `LicenseInformation` in DB | Display-only; never read for decisions | None |
| 12 | Replay old marker file (copy of an earlier `trust.m1`) | Max across three markers; the others hold the later value | If all three plus `install.key` are replaced with an earlier snapshot (admin, file-level backup), rollback succeeds down to that snapshot's time. Accepted. |
| 13 | Whole-VM / whole-disk snapshot revert | None possible offline | Accepted; stated in §1.2 |
| 14 | Replay clock-reset token | Nonce challenge + `consumedResetTokens` + 7-day validity + device binding | None practical |
| 15 | Owner private key theft | Encrypted PKCS#8 + DPAPI CurrentUser + passphrase; never in repo/installer; secret scanning; offline backups | If stolen: forged licenses accepted until customers take a key-revocation update |
| 16 | Tamper with the LicenseManager ledger | Hash chain, verified on startup | The owner's own machine; tamper-evident, not tamper-proof |
| 17 | Malicious request code (oversized / crafted JSON) to the owner | Size limits, checksum, strict parsing, no code paths that execute content | Low |
| 18 | Use the app while `Invalid`/`Restricted` via the UI bypass | Enforcement in the Application pipeline, not the UI | Requires patching (row 9) |

---

## 16. Optional Future Hardening (not V1)

- A small **LocalSystem Windows service** that owns markers and license state, with the UI app talking to it over a named pipe. Standard users could then no longer overwrite markers at all. The cost is installer and IPC complexity, so it is deferred.
- **TPM-based sealing** of `K_install`, which would stop admins from trivially extracting it.
- Obfuscation of `YourPOS.Licensing` in Release builds.

---

## 17. Open Questions / Objections for Project Lead

1. **`backup.restore` blocked in Restricted/Invalid.** **Resolved (D7).** `BACKUP-RESTORE.md` §7 states that restore never touches `license\` or `state\` and forces a license re-check (D14).
2. **`sales.receipt.reprint` allowed in Restricted.** **Resolved (D7).**
3. **`customers.manage`, `suppliers.manage`, `expenses.categories.manage`, `roles.manage` blocked in Restricted.** **Resolved (D7)**, together with `settings.manage` blocked and `settings.device.manage` allowed.
4. **Installer responsibilities.** **Resolved (D15):** `DEPLOYMENT.md` §5.6 pre-creates the files Administrators-owned with the §8.2 ACLs and creates `HKLM\SOFTWARE\YourPOS\State`.
5. **Pre-login license screens.** **Resolved (D5, R11):** request code and status are anonymous; import is split into `InstallInitialLicenseCommand` (anonymous, zero users only) and `InstallLicenseCommand` (`license.manage` + step-up).
6. **Project reference direction.** **Resolved (D4):** `YourPOS.Licensing` references no YourPOS project; Infrastructure adapts it (§10.2). This supersedes the earlier proposal that Licensing reference Application.
7. **`dbHint` table names.** **Resolved:** `sales.completed_at`, `stock_movements.occurred_at`, `audit_logs.occurred_at`, all from `IClock` (D16: no DB `now()` defaults).
8. **Test project for Licensing.** **Resolved (D4):** `tests/YourPOS.Licensing.Tests`.
9. **Clock tolerances as compiled-in constants.** **Resolved (D16).**
10. **Clock-reset token as the single recovery instrument.** **Resolved (D16):** it is the only rollback-recovery path; no offline master password.
