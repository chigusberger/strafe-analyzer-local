# CS:S x64 binary analysis — initial inventory

Date: 2026-12-28  
Repository branch: `develop`  
Purpose: static reconnaissance for a local-only Strafe Analyzer port. This document records observations from the user-supplied Steam installation archives; it does not claim runtime compatibility.

## Inputs and architecture

The supplied archives contain two distinct trees:

- Base game `bin/x64/` from `bin.zip`.
- Game client `bin/x64/` from `bin(1).zip`.

The PE COFF machine field for all listed x64 modules is `0x8664` (AMD64); the optional-header magic is `0x20B` (PE32+). The supplied `cstrike_win64.exe` also reports `0x8664`. The parallel `bin/client.dll` and `bin/server.dll` files in the second archive are 32-bit, while the `bin/x64/` copies are 64-bit. This confirms that the installation contains parallel x86 and x64 binaries; the analyzer must use the x64 tree when injected into `cstrike_win64.exe`.

## Key x64 modules

| Module | Size (bytes) | SHA-256 |
|---|---:|---|
| `client.dll` | 6,735,512 | `393d199fb60da6b2333b7f610b175b5b682cfd0e3ed3cd672bb17fbea66d5613` |
| `server.dll` | 7,888,536 | `5dd40ac953a64f7a865333c2d13d42b6c8b10123ff0cc9b0513e78aed67fad6c` |
| `engine.dll` | 5,090,456 | `4f6edd07d2555e19a6ab84d66a9efe595e4e8dd89795c2715e5cf8a34b182d22` |
| `inputsystem.dll` | 252,568 | `5a61e473c9e8c59103edcd97ceb95d08174ac2036564a44a7323eb7233513beb` |
| `vgui2.dll` | 542,360 | `aeb4842f13f3b65d4b360704f65f26f73329a6d857edff395a383ca74f35f25c` |
| `vguimatsurface.dll` | 1,198,232 | `f5a6a0344b06a1cc40aa9a9ad43105655a94147708682ada769e85258b55ec87` |
| `GameUI.dll` | 2,077,848 | `377f1101ba675a76f24fcac1aeaae5db981da5f1a1aa6a63be8df1cabd32e798` |
| `ServerBrowser.dll` | 1,303,192 | `a246b677f25eb6e47be8827291a5eb3557b1151c003b0e899c808cd120e761dc` |

The x64 client exports `CreateInterface` and `cvar`. The engine, VGUI and input modules inspected also export `CreateInterface`. This is consistent with resolving public Source interfaces through their module factories rather than reusing old absolute x86 addresses.

## Interface version strings observed

Strings in the x64 client and related modules include:

- Client: `VClient017`, `VClientEntityList003`, `VClientPrediction001`.
- Engine: `VEngineClient014`, `VEngineModel016`, `VEngineRenderView014`, `VEngineCvar004`, `VDebugOverlay003`.
- Input: `InputSystemVersion001`.
- VGUI: `VGUI_Panel009`, `VGUI_Surface030`, `VGUI_Input005`, `VGUI_Scheme010`.
- Game UI: `GameUI011`.

These are observed strings, not yet proof that every factory returns a non-null interface at runtime. The current `seek_interface` implementation probes numbered versions, so these names are compatible with its lookup strategy. Module names are case-insensitive on Windows; the x64 installation uses `GameUI.dll` and `ServerBrowser.dll`.

## Client RTTI / symbol clues

The x64 `client.dll` contains decorated RTTI names:

- `.?AVCUserCmd@@`
- `.?AVIClientMode@@`
- `.?AVClientModeShared@@`
- `.?AVClientModeCSNormal@@`
- `.?AVCInput@@`

It also contains interface/version strings and the Source client build path under `rel_multiplayer_win64`. These findings confirm that the relevant class metadata is present in the x64 client image. They do **not** reveal object addresses, vtable indices, field offsets, or a safe hook target by themselves.

A first disassembly of the exported `CreateInterface` entry confirms a 64-bit factory implementation using RIP-relative addressing and pointer-sized registry nodes. This is a useful baseline for future x64 analysis; it is not a signature for ClientMode or CGlobalVars.

## Implications for the port

1. Keep module/interface discovery based on `GetModuleHandleA` + `GetProcAddress("CreateInterface")` where the interface is public and the returned interface version is confirmed.
2. Do not carry forward the legacy x86 `A3 imm32` global-variable scan. It cannot be used as-is in x64 code; x64 references are commonly RIP-relative and must be decoded with instruction-aware logic.
3. Do not treat the current x64 `CUserCmd` offsets in `Indices.cpp` as verified. RTTI presence does not establish layout. Validate the structure against actual code paths and access patterns in this exact binary.
4. Do not infer ClientMode from the old x86 `client_vtable[10] + 0x5` expression. The x64 object construction and pointer indirection must be derived from this build.
5. The x64 early return in `Interfaces::Initialize` remains intentional. It prevents the DLL from installing hooks while ABI details are unknown.

## Additional x64 ABI audit

The original hook declarations were written around the 32-bit Windows calling conventions. On Windows x64, member-function hooks receive the object pointer as the first ordinary argument; retaining the old x86 `ecx/edx` shim parameters shifts every subsequent argument and corrupts the callback ABI.

The x64 callback declarations and trampoline calls have now been split from the x86 declarations for:

- `IClientMode::CreateMove` — explicit object pointer, sample time, and `CUserCmd*`.
- `IPanel::PaintTraverse` — explicit panel interface pointer and three method arguments.
- `ISurface::LockCursor` — explicit surface pointer.

The CreateMove hook now preserves the original method's boolean return value and calls the original only once when the command is null/invalid. PaintTraverse also now stops after handling the matching panel instead of falling through into the next switch case. The obsolete GameUI connection hook was subsequently removed together with the server-browser tab and `Servers.h` dependency. The remaining three callbacks are source-level ABI/control-flow corrections; they do not prove that the selected vtable indices or the actual target functions are correct for this game build. The Sync Trainer history cap was also corrected: its previous subtraction-based trimming loop had a negative loop bound and never discarded old entries; the updated implementation safely trims to the configured count and guards an empty tick history. The fail-closed initialization guard remains enabled.

## Next engineering steps

- Build a reproducible PE/RTTI inspection utility or use an instruction-aware disassembler to map the x64 class metadata and references.
- Resolve public interfaces first, checking each returned pointer and its vtable before use.
- Trace the x64 client initialization path to locate ClientMode and global timing data without assuming x86 instruction encodings.
- Derive vtable indices from the actual x64 vtables for the exact hooked interfaces.
- Derive and validate `CUserCmd`, `CGlobalVars`, entity subobject offsets, and all callback signatures.
- Only after these checks should the fail-closed guard be removed. Follow with a local `-insecure` runtime test and CI build.

## Build status

GitHub Actions run [#111](https://github.com/chigusberger/strafe-analyzer-local/actions/runs/52347118590) completed successfully for branch `develop` at commit `05203f097b537cfbc35137a1075cdda8d77bf7df`. NuGet restore, Analyzer DLL Release x64 build, self-contained x64 Injector publish, and artifact upload all succeeded. The follow-up documentation-only workflow run #110 also succeeded. Artifact: `StrafeAnalyzerLocal-Windows-x64`. The run verifies compilation and packaging, not runtime compatibility.

A successful compile and PE-header check establish architecture/build packaging only. They do not establish successful injection, hook compatibility, or correct analyzer behavior in the live game.

## ABI validation ledger

| Area | Current evidence | Status |
|---|---|---|
| PE architecture | Supplied `client.dll`, `engine.dll`, `server.dll` and game executable are PE32+ AMD64 | Confirmed |
| Public interface factories | `CreateInterface` exports and version strings are present in the supplied x64 modules | Static evidence only; factory return values need runtime confirmation |
| `IClientMode` / `ClientMode` instance | RTTI names for `IClientMode`, `ClientModeShared`, and `ClientModeCSNormal` are present | Not resolved |
| `CGlobalVars` | No verified x64 global pointer or instruction signature has been established | Not resolved |
| `CUserCmd` fields | Current x64 offsets in `Indices.cpp` are provisional guesses | Not verified; must not be used to enable hooks |
| Hook vtable slots | Existing indices are inherited from the x86 implementation | Not verified for x64 |
| Entity subobjects | `animating()` and `networkable()` use pointer-size-adjusted offsets, but object layout is not proven | Not verified |
| Hook ABI declarations | x64 callbacks now take explicit object pointers as ordinary first arguments | Source-level correction; target signatures still need validation |

### Why the x86-to-x64 port is not a mechanical conversion

The x64 client is a separate PE image with different code generation, pointer width, object layout, and potentially different interface implementations and vtable ordering. The old x86 `A3 imm32` scan for globals and the old `client_vtable[10] + 0x5` ClientMode discovery are not valid x64 recipes. Likewise, adding eight bytes to an x86 `CUserCmd` offset is not a reliable layout derivation: padding, member types, inheritance, and build-specific changes must be established independently. A successful x64 link only proves that the source can be compiled for AMD64.

The fail-closed guard in `Interfaces::Initialize()` therefore remains required. Do not remove it until every row above that affects initialization and hooks has evidence for this exact game build, followed by a controlled local `-insecure` runtime test.

## RTTI metadata extraction (2026-12-28)

A second, structure-aware pass parsed the x64 MSVC RTTI records in the supplied `client.dll`. The PE section map was used to convert file offsets to RVAs before interpreting the metadata; this corrects an earlier rough offset note in the investigation history.

The following records were validated as x64 Complete Object Locators (signature `1`), with their Class Hierarchy Descriptors and Base Class Arrays:

| Complete type | TypeDescriptor RVA | COL offset | Base hierarchy |
|---|---:|---:|---|
| `IClientMode` | `0x5E1A30` | `0x0` | `IClientMode` |
| `ClientModeShared` | `0x5E1A58` | `0x0` | `ClientModeShared`, `IClientMode`, `CGameEventListener`, `IGameEventListener2` |
| `ClientModeShared` secondary subobject | `0x5E1A58` | `0x8` | Same hierarchy, secondary base view |
| `ClientModeCSNormal` | `0x5E6398` | `0x0` | `ClientModeCSNormal`, `ClientModeShared`, `IClientMode`, `CGameEventListener`, `IGameEventListener2` |
| `ClientModeCSNormal` secondary subobject | `0x5E6398` | `0x8` | Same hierarchy, secondary base view |
| `CUserCmd` | `0x5DFD20` | `0x0` | `CUserCmd` |

This establishes that the actual x64 client contains the expected `ClientModeCSNormal → ClientModeShared → IClientMode` RTTI inheritance chain. The RTTI also records secondary subobjects at offset `0x8` for the event-listener bases. That is concrete inheritance metadata, not a discovery of the live ClientMode instance or a proof that a particular interface pointer can be safely hooked.

The associated vftable metadata was also located. The `ClientModeShared` and `ClientModeCSNormal` primary vftables contain executable function pointers in the client image; the `IClientMode` interface vftable is populated with a common pure-virtual stub. The secondary vftables are distinct. These observations confirm the class metadata and multiple-inheritance layout, but the virtual method names and the correct live object/vtable selection have not yet been mapped conclusively. Therefore the legacy `create_move_idx = 21` remains unverified for the actual x64 object and must not be enabled on this evidence alone.

The `CUserCmd` RTTI record confirms that the type exists and has a vftable. It does not expose member offsets. The current x64 field offsets in `Indices.cpp` remain hypotheses; no field offset has been promoted to confirmed status by this pass.

### Consequence

This pass narrows the ClientMode investigation: the concrete class and its inheritance metadata are now identified, and the x64 secondary-base offsets are directly evidenced. The remaining hard problem is locating the live instance and mapping the correct virtual method slots and command/global layouts from executable code. Keep the x64 fail-closed guard enabled until those are independently validated.


## Runtime investigation update (2026-12-28)

A user-provided log from the supplied CS:S x64 build confirms that the resolver found the expected PE fingerprint, a live ClientMode object and CreateMove slot, and a plausible CGlobalVars pointer/timing layout. The native `GetAllClasses` call returned a full 64-bit process pointer. The ClientClass chain contained 200 nodes and terminated at a null `m_pNext`; the log reached “ClientClass and RecvTable chain validated” and then “Interfaces and hooks initialized successfully”.

The game subsequently exited after hook initialization. This establishes that the crash is not caused by the old early interface-discovery failure. It also means the previous runtime hook activation was premature. The current source therefore restores a fail-closed x64 path before any netvar traversal or hook installation. The log does not isolate a single crashing instruction: possible remaining causes include the legacy `RecvProp` layout, nested RecvTable interpretation, CUserCmd field offsets, hook calling conventions, panel/surface vtable indices, and Entity vtable/member assumptions. These must be checked independently instead of enabling all hooks together.

A full-width return type is now used for `GetAllClasses`; no RVA rebasing heuristic is performed for this build because the runtime log proves that the function returns a normal process pointer. The x64 runtime hooks remain disabled until all accessed structures and callback signatures have evidence.


## Source netvar structure layout audit (2026-12-28)

The user-supplied runtime log includes raw 64-byte dumps of live `RecvTable` objects. These confirm the x64 prefix layout used by the current declaration:

| Offset | Field | Observed representation |
|---:|---|---|
| `0x00` | `m_pProps` | 64-bit pointer |
| `0x08` | `m_nProps` | 32-bit count followed by alignment padding |
| `0x10` | `m_pDecoder` | 64-bit pointer |
| `0x18` | `m_pNetTableName` | 64-bit pointer |
| `0x20` | `m_bInitialized` / `m_bInMainList` | two one-byte flags |

The runtime bytes are consistent across many tables and both captures. The corresponding MSVC x64 layout is 0x28 bytes. The native Source `RecvProp` declaration, with x64 pointer alignment, yields `m_pDataTable` at 0x40, `m_Offset` at 0x48, `m_ElementStride` at 0x4C, `m_nElements` at 0x50, `m_pParentArrayPropName` at 0x58, and a 0x60-byte structure. The `ClientClass` declaration yields `m_pNetworkName` at 0x10, `m_pRecvTable` at 0x18, `m_pNext` at 0x20, `m_ClassID` at 0x28, and a 0x30-byte structure.

Compile-time `offsetof` and `sizeof` assertions for these x64 layouts have been added to `IBaseClientDLL.h`. These assertions ensure the compiler's layout matches the expected ABI; they do not prove that the live game uses this exact SDK variant or that every nested table/property pointer is safe. In particular, recursive table semantics, array properties, proxy callbacks, and all consumer-side netvar offsets remain unvalidated. Therefore x64 netvar traversal and hooks remain disabled.

## Original loader reference

The public original repository contains a loader screenshot but does not include loader source code. The screenshot's visual structure is a dark two-column window: compact title bar, left-side onboarding/disclaimer and a prominent bottom `Enable` action, right-side update/upcoming panels, restrained amber links, and a small version footer. This is the visual reference for the local launcher. Account/login, donation, Discord, and remote-update/backend elements are not required for the local fork and should not be recreated. The local equivalent should retain the original compact dark presentation and make the `Enable` action perform local game detection and injection without remote dependencies. Auto-injection may load the x64 DLL after the user's explicit local `-insecure` acknowledgement. In the current fail-closed/no-hooks build, loading the module does not activate analyzer features: initialization deliberately exits before netvar traversal and hook installation. The launcher must describe this accurately and must not imply that the analyzer is operational until ABI validation is complete.


## Ghidra XML export audit (2026-12-28)

A full Ghidra 12.2 XML program export for the supplied x64 `client.dll` was provided and parsed. The export identifies the program as AMD64 PE32+ with image base `0x180000000`, contains 13,453 function records and 4,632 symbol records, and preserves code-block boundaries, defined-data addresses, relocations, and RTTI-related data. It does not contain instruction bytes, disassembly text, decompiler output, or cross-reference records. Consequently, it is useful for address inventory and corroborating data placement, but it cannot independently establish the semantics of a vtable slot or the field accesses inside `CUserCmd`.

The export records a function beginning at `0x1800E6C80` with range `0x1800E6C80–0x1800E6CC4`, and defined data at `0x180479EE8` and `0x1805B1280`. These addresses coincide with candidate locations already being investigated, but the XML alone does not label the function as `CreateMove` or prove that either data location is the live ClientMode vftable/global pointer. They remain candidates, not newly confirmed ABI facts.

The next useful static-analysis input is a Ghidra listing/decompiler export for the candidate initializer, the function at `0x1800E6C80`, the code that references the ClientMode vftable, and all code that reads or writes `CUserCmd` members. Include cross-references and instruction bytes. Until those are available and correlated with the supplied runtime log, the x64 early return remains mandatory.


## Independent raw-PE verification of ClientMode vftable (2026-12-28)

The Ghidra export was cross-checked against the original PE bytes, using the PE section table to translate VA to file offset (rather than relying on a disassembler's section display). The 8-byte entries beginning at VA `0x180479EE8` are valid pointers into the executable `.text` image. The first 32 entries include:

| Slot | Target VA |
|---:|---:|
| 0 | `0x1801F3DE0` |
| 1 | `0x1801F4D60` |
| 2 | `0x1801F4B80` |
| 16 | `0x1800E81B0` |
| 17 | `0x1801F4EC0` |
| 18 | `0x1800E84E0` |
| 19 | `0x1800E79B0` |
| 20 | `0x1800E8170` |
| 21 | `0x1800E6C80` |
| 22 | `0x1800E8010` |
| 23 | `0x1800E80F0` |

This independently confirms that slot 21 of the vftable at `0x180479EE8` points to the wrapper at `0x1800E6C80`. Disassembly of that wrapper shows it saves `R8` and `XMM1`, obtains an object through `FUN_18009A420`, then tail-jumps through vtable byte offset `0x770` on that returned object. Thus the wrapper's incoming register usage is consistent with the Microsoft x64 ABI for a member call with the command pointer in R8 and the floating sample-time parameter in XMM1. This confirms the slot-to-wrapper relationship and the wrapper's register forwarding, but not the internal command-field layout or the semantics of the downstream virtual method at slot 238.

The data at VA `0x1805B1280` begins with pointer `0x1805B1630` in the on-disk image. Since this is an on-disk initialized value and not a live process capture, it must not be interpreted as the runtime `CGlobalVars` pointer without tracing its relocation and initialization path. Any prior assertion that this address alone proves the live globals pointer is too strong; runtime evidence and instruction-level dataflow are still required.


## Reassessment of candidate CreateMove wrapper and ClientMode identification (2026-12-28)

A direct disassembly with LLVM's PE-aware x86-64 decoder was performed against the supplied `bin/x64/client.dll` bytes. This corrects an earlier overstatement in the investigation notes.

At `0x1800E6C80`, the code is:

- saves incoming `R8` in `RBX`;
- saves `XMM1` in `XMM6`;
- calls `0x18009A420`, which loads a pointer-sized global from `0x1805F7C98`;
- if non-null, loads the object's vtable and tail-jumps through byte offset `0x770` (slot 238).

It does not dereference the incoming `RCX` object, nor does it read fields from the incoming command pointer. Therefore the function at slot 21 of the table at `0x180479EE8` is confirmed to be a forwarding wrapper with this register behavior, but the available static evidence does not establish that it is the semantic `IClientMode::CreateMove` implementation expected by the legacy hook. Slot 21 must not be described as fully validated for hooking until the downstream object's class and slot 238 target are resolved.

A further disassembly of the initializer at `0x1801F4A23` shows it writes the table address `0x180479EE8` into an object at `0x180690020`. Nearby RTTI/name data at `0x180479EC8` contains the literal `CounterStrikeViewport`. This is evidence that the earlier assumption identifying the object at `0x180690020` as `ClientModeCSNormal` may be wrong. The object and vftable need re-identification through the complete-object-locator immediately preceding the vftable and constructor call graph before using it as ClientMode.

The global at `0x1805F7C98` is pointer-initialized through PE relocations and its on-disk bytes cannot identify the runtime pointee. The separate global at `0x1805B1280` contains an on-disk pointer to `0x1805B1630`, but that is not sufficient to label it `CGlobalVars` either. Previous wording suggesting that the candidate globals pointer or slot-21 wrapper had been semantically validated should be treated as superseded by this stricter assessment.

**Current decision:** keep x64 hooks disabled. The next static task is to resolve the COL/vftable identity around `0x180479EE8`, then follow the wrapper's global object and slot-238 target. Separately, the x64 `CUserCmd` offsets and VGUI hook slots remain unverified.


## VGUI x64 module inventory and next required analysis input (2026-12-28)

The exact x64 VGUI modules were extracted from the supplied bin.zip and independently fingerprinted:

| Module | Image base | SizeOfImage | SHA-256 |
|---|---:|---:|---|
| vgui2.dll | 0x180000000 | 0x95000 | aeb4842f13f3b65d4b360704f65f26f73329a6d857edff395a383ca74f35f25c |
| vguimatsurface.dll | 0x180000000 | 0x14A000 | f5a6a0344b06a1cc40aa9a9ad43105655a94147708682ada769e85258b55ec87 |

Both modules are confirmed AMD64 PE32+ images from the supplied installation. The current source still carries legacy x86-derived VGUI indices (IPanel::PaintTraverse = 41, ISurface::LockCursor = 61) and x64 callbacks with explicit object pointers. Neither the indices nor the precise method prototypes have yet been established against these x64 VGUI vtables. No VGUI hook should be enabled on this basis.

### Static VGUI analysis from supplied binaries (2026-12-29)

The requested Ghidra XML and matching bytes exports have now been supplied for both modules, and the original PE files are also available for independent inspection. The exports identify the actual x64 build paths and preserve the module image base and memory map.

The raw binaries confirm the interface registration strings:
- `vgui2.dll`: `VGUI_Panel009` at file offset `0x5C5B8`, `VGUI_Surface030` at `0x5B918`, `VGUI_Input005` at `0x57770`, `VGUI_Scheme010` at `0x5A328`.
- `vguimatsurface.dll`: `VGUI_Surface030` at `0xC4260`, `VGUI_Panel009` at `0xC7140`, and `VGUI_InputInternal001` at `0xC5078`.

The RTTI strings also confirm the relevant implementation classes exist: `VPanel`, `VPanelWrapper`, `CWin32Surface` in `vgui2.dll`, and `CMatSystemSurface`, `CMatEmbeddedPanel`, `IClientPanel` in `vguimatsurface.dll`. This identifies the likely implementation families but does not, by itself, establish the exact live interface object, vtable address, slot number, or hook prototype.

The XML export contains mostly auto-generated `FUN_...` function labels and does not preserve interface method names. The next static pass therefore needs to correlate RTTI Complete Object Locators and vftables with the factory registration objects, then trace calls through the concrete implementations. Until those correlations are complete, the legacy indices `IPanel::PaintTraverse = 41` and `ISurface::LockCursor = 61` remain unverified and must stay disabled. No additional user-provided module export is required at this stage.


## Runtime VGUI vtable capture from build #166 (2026-12-29)

A user-provided runtime log from build #166 records the actual factory-returned interface objects and their vtables in the running CS:S x64 process. All listed object and vtable addresses were readable, and the expected method entries were executable at the time of capture.

| Interface | Runtime vtable | Observed slot range | Relevant observation |
|---|---:|---:|---|
| `VClient` | `0x00007FFDE912F260` | 0–63 | Entries predominantly resolve into `client.dll`; slot 21 is RVA `0xD6E50` in this runtime table. |
| `VClientEntityList` | `0x00007FFDE9130728` | 0–8 | Entries resolve into `client.dll`. |
| `VEngineClient` | `0x00007FFDE9FB81A0` | 0–63 | Entries predominantly resolve into `engine.dll`. |
| `VGUI_Panel` | `0x00007FFE3F2DDDA8` | 0–62 | Most entries resolve into `vgui2.dll`; slot 41 is an executable address in a private/unknown region, not identified as a vgui2.dll image function by the current logger. |
| `VGUI_Surface` | `0x00007FFE34B163B8` | 0–95 | Entries resolve into `vguimatsurface.dll`; slot 61 resolves to module RVA `0x139A0`. |
| `InputSystem` | `0x00007FFE69EE38D8` | 0–31 | Entries resolve into an executable module currently labelled `other`; module identity was not included in the log. |

The capture establishes that the factory-returned interfaces have live, readable vtables and that the VGUI surface slot 61 points into the expected `vguimatsurface.dll` image. It does **not** establish that slot 61 is semantically `LockCursor`; that requires matching the target RVA `0x139A0` to the implementation by disassembly or cross-references. Likewise, the `VGUI_Panel` slot 41 target is not a normal `vgui2.dll` image address in this capture, so the legacy `PaintTraverse = 41` assumption is specifically suspect and must not be hooked. It may be a dynamically generated thunk or another executable mapping; the present logger does not record its allocation type or owning allocation base.

The `VClient` table observed at runtime is not the statically identified candidate vftable at image RVA `0x479EE8`; the log's slot 21 points to client RVA `0xD6E50`, while the static candidate table's slot 21 points to the wrapper at RVA `0x0E6C80`. This discrepancy is further evidence that the earlier static candidate object is not the live public `VClient` object and must not be conflated with `IClientMode`.

### Runtime capture conclusion

- Public factory resolution is confirmed for the six logged interfaces.
- VGUI interface objects and vtables are readable in the live process.
- `ISurface` slot 61 is a valid executable target in `vguimatsurface.dll`, but method identity and callback prototype remain unproven.
- `IPanel` slot 41 is an executable target outside the identified `vgui2.dll` image; it is not safe to hook based on the old index.
- No evidence in this capture validates `ClientMode`, `CUserCmd`, `RecvProp`, entity subobject layouts, or CreateMove callback semantics.
- The fail-closed guard therefore remains required; no hook has been activated.

### Next static investigation

Resolve the owner/allocation metadata and disassemble the private executable target at the runtime `VGUI_Panel` slot 41, then trace calls to the `vgui2.dll` implementations. Separately disassemble `vguimatsurface.dll + 0x139A0` and compare it with known `ISurface::LockCursor` call paths. Extend the diagnostic output to include `VirtualQuery` allocation base/type/protection and full owner-module path so that any non-image executable target can be classified without guessing.


## Disassembly of the runtime VGUI surface slot 61 (2026-12-29)

The runtime capture from build #166 maps `VGUI_Surface` slot 61 to `vguimatsurface.dll + 0x139A0`. The exact bytes at that RVA were disassembled from the user-supplied PE image:

```asm
; vguimatsurface.dll + 0x139A0
xor ecx, ecx
jmp  vguimatsurface.dll + 0x4C70
```

The target is therefore a short forwarding stub, not a complete method body. The shared target at RVA `0x4C70` reads and writes module globals, checks state flags, and conditionally tail-jumps through an indirect function pointer at RVA `0xC5368`. The stub does not read the incoming `this` pointer and forces `ECX=0` before entering the shared routine. This is inconsistent with the expected ordinary `ISurface::LockCursor(ISurface*)` member-call shape, which would receive the interface object in `RCX`. Consequently, slot 61 must **not** be treated as `LockCursor` and must not be hooked using the current callback signature. The old index is disproven for the runtime factory-returned `VGUI_Surface` object.

The target at `vguimatsurface.dll + 0x4C70` appears to be a shared state/dispatch routine; its precise semantic name is not established by this disassembly alone. No replacement slot is selected. Identifying the correct method requires following references to the dispatch pointer at `+0xC5368`, resolving its initialization, and matching the call sites to the public surface interface method order.

The runtime `VGUI_Panel` slot 41 address was also captured as a private executable address `0x000002051694F590`, rather than an address inside the `vgui2.dll` image. The existing diagnostic did not record its `MEMORY_BASIC_INFORMATION` allocation base/type or the complete owning module path, so it cannot yet be distinguished between a generated thunk, JIT/dynamic stub, or another mapped executable region. Do not hook it.

### Updated hook safety decision

Both legacy VGUI hook assumptions are now explicitly rejected for this runtime build:
- `IPanel::PaintTraverse = 41`: unverified private executable target; disabled.
- `ISurface::LockCursor = 61`: statically disassembled stub that clears `ECX` and dispatches to a shared global routine; not a normal `LockCursor` member target; disabled.

No VGUI replacement index is guessed. The x64 fail-closed guard remains in place and no hooks are installed.


## Runtime executable-allocation classification from build #169 (2026-12-29)

A second user-provided runtime capture records the allocation metadata for executable interface-vtable entries. The addresses are process-specific (ASLR) and should be compared by module/RVA and allocation class, not by absolute address.

The important result is that several vtable entries are executable but are **not backed by a PE image**:

| Interface | Slot | Runtime target | Allocation base | Type / protection |
|---|---:|---:|---:|---|
| `VClient` | 36 | private executable address | `0x000001F66FD40000` | `MEM_PRIVATE`, `0x40` |
| `VEngineClient` | 10 | private executable address | `0x000001F66FD40000` | `MEM_PRIVATE`, `0x40` |
| `VGUI_Panel` | 41 | private executable address | `0x000001F66FD40000` | `MEM_PRIVATE`, `0x40` |

The shared allocation base is notable: these entries may be generated dispatch/thunk code or another runtime-generated executable region. The log does not include the bytes at those addresses, so their exact purpose cannot yet be identified. They must not be treated as ordinary methods belonging to `client.dll`, `engine.dll`, or `vgui2.dll`, and must not be hooked by assuming the legacy interface method signature.

By contrast, the other sampled entries in the three interface tables resolve into the expected PE images:
- `VClient` entries mostly resolve into the running `client.dll` image.
- `VEngineClient` entries mostly resolve into `engine.dll`.
- `VGUI_Panel` entries mostly resolve into `vgui2.dll`.
- `VGUI_Surface` slot 61 resolves into `vguimatsurface.dll + 0x139A0`, but the previous disassembly already showed that this target clears `ECX` and tail-dispatches through a shared routine. It is not validated as `LockCursor`.
- The `InputSystem` entries resolve into `inputsystem.dll`.

The capture also confirms that the resolver's safe-mode behavior is working as intended: it logs the interface metadata, reports that the x64 ABI is incomplete, installs no hooks, and unloads the analyzer DLL. There is no crash or evidence of hook execution in this log.

### Consequence for further work

Do not enable `VClient` slot 36, `VEngineClient` slot 10, or `VGUI_Panel` slot 41. The next useful evidence would be a small read-only byte dump around each private executable target (for example, 32 bytes before and 64 bytes after), plus `VirtualQuery` region metadata and the containing allocation's first page. Disassemble those bytes as x86-64 and determine whether they are stable forwarding thunks, instrumentation stubs, or something else. This should be done without patching or invoking the targets. The current fail-closed guard remains mandatory.


## Build #171 read-only private thunk byte capture (2026-12-29)

Build #171 adds a bounded, read-only 32-byte dump for executable vtable targets whose memory region is classified as `MEM_PRIVATE`. The dump is emitted only after `VirtualQuery` confirms the target is readable and the allocation is private. The diagnostic does not call, patch, or change page protection on these addresses.

The previously uploaded `analyzer(5).log` is timestamped 2026-12-29 01:46 and contains allocation metadata but **does not contain** the new `private-code-bytes=` records. It therefore predates the #171 diagnostic and cannot be used to disassemble the private targets. The next log must come from #171 or a later build. The only required records are the three lines for `VClient slot=36`, `VEngineClient slot=10`, and `VGUI_Panel slot=41`; no screenshots or further Ghidra export are needed.

The purpose of the byte capture is to classify the private executable entries without invoking them. Even if they decode as simple jumps, their destination and ABI must be independently identified before considering any hook. The fail-closed guard remains enabled.


## Build #171 runtime private executable target disassembly (2026-12-29)

The runtime log `analyzer(6).log` from 01:58:20 contains all three requested byte captures. The targets are in one `MEM_PRIVATE` executable allocation (allocation base `0x00000146FB660000`, protection `0x40`), but their entry bytes are **not** simple absolute/relative jump stubs:

| Interface / slot | First bytes | Initial interpretation |
|---|---|---|
| `VClient[36]` | `4C 8B DC 53 55 57 41 54 41 55 41 57 48 81 EC 68 01 00 00...` | Full MSVC x64-style function prologue: saves nonvolatile registers and reserves 0x168 bytes of stack. |
| `VEngineClient[10]` | `48 89 5C 24 08 57 48 83 EC 20 83 3D 43 39 04 00 00...` | Full function prologue with stack setup, then RIP-relative state read and conditional logic. |
| `VGUI_Panel[41]` | `40 53 48 83 EC 20 48 8B DA FF 15 21 8C 13 00 48 8B 05 6A 8C 13 00...` | Full function prologue; calls through an RIP-relative indirect pointer, then reads another RIP-relative global. |

These observations make the targets look like executable function bodies or instrumented wrappers rather than tiny jump-only thunks. However, the log contains only 32 bytes per entry, not enough to recover complete control flow, call targets, argument use, or method semantics. The common allocation base suggests a shared runtime code allocation, but does not identify which component created it or whether the functions are stable across launches.

**No hook index or callback signature is validated by these bytes.** In particular, do not infer that `VClient[36]` is `GetAllClasses`, that `VEngineClient[10]` is a specific engine method, or that `VGUI_Panel[41]` is `PaintTraverse` merely from the legacy SDK order. The earlier conclusion that the VGUI slot 41 target was simply an unexplained thunk is refined: it begins with a normal function prologue and contains an indirect call, so full disassembly and dataflow are needed.

The diagnostic has now answered the narrow question it was designed for. Further byte dumps from the user are not necessary. The next static pass can be done against the supplied local x64 PE files and these exact runtime bytes; until the full methods and their ABI are identified, the fail-closed early return remains correct. The runtime log confirms safe shutdown: no hooks installed and the analyzer DLL unloaded.


## Defensive x64 boundary hardening

The source now enforces the current research boundary in two places, not just in the interface resolver:
- `Hooks::Initialize()` returns immediately on `_WIN64` before MinHook initialization or target resolution. This prevents accidental future call paths from installing unvalidated x64 hooks.
- `IBaseClientDLL::get_client_classes()` returns null on `_WIN64` until the complete `ClientClass`/`RecvProp` layout and callback ABI are proven. The earlier runtime log demonstrated that a class-list pointer was returned and traversed successfully in a prior experiment, but it did not prove all member offsets or callback signatures. This conservative guard prevents feature code from accidentally walking a partially validated structure.

The launcher success dialog and status text were also corrected: successful `LoadLibraryW` only means the module entry point ran. In the current safe-mode build, the analyzer performs diagnostics, installs no hooks, and unloads itself; the menu and feature functions are not available. This avoids telling the user to expect an in-game menu that the current build intentionally cannot create.


## x64 field-access boundary audit

The source audit found that `CUserCmd` still exposed provisional offsets through inline accessors even though hook installation and ClientClass traversal were already disabled. These accessors are now fail-closed on `_WIN64`: they return neutral values and do not dereference the provisional field offsets. The original x86 implementations are unchanged.

The same guard was added to `CGlobalVars::frame_time()` and `interval_per_tick()`. This prevents a future feature path from accidentally treating the previously observed pointer/timing values as proof that the full x64 structure layout is correct.

This is a defensive boundary, not a claim that the x64 movement features are implemented. The current x64 build remains diagnostic-only. To restore feature reads, each field must be matched to the actual runtime structure using disassembly and independently validated dataflow, not copied from the x86 SDK.


## Independent disassembly of ClientMode candidates (2026-12-29)

The supplied `bin(1).zip` was extracted and the x64 `client.dll` was disassembled locally with LLVM objdump. The image matches the previously recorded PE identity (PE32+, ImageBase `0x180000000`, SizeOfImage `0x762000`).

### Static candidate at RVA 0x0E6C80

The bytes at `client.dll + 0x0E6C80` decode as:

```asm
push rbx
sub  rsp, 0x30
movaps [rsp+0x20], xmm6
mov  rbx, r8
movaps xmm6, xmm1
call client.dll + 0x99420
mov  rcx, rax
test rax, rax
jne  +0x0D
mov  al, 1
...
mov  rax, [rax]
mov  r8, rbx
movaps xmm1, xmm6
...
jmp  qword ptr [rax+0x770]
```

This is a forwarding wrapper that obtains an object from an internal helper and tail-dispatches through that object's vtable at byte offset `0x770` (slot 238). It does not itself establish that the object is `ClientModeCSNormal`, nor that the method is `CreateMove`. The previous interpretation of this RVA as a proven CreateMove entry is therefore rejected.

### Runtime public VClient slot 21 target at RVA 0x0D6E50

The corresponding image bytes decode as a substantial function with arguments consumed in `EDX`, `R8`, and `R9B`, stack locals, several calls through global interface pointers, and a return. This is not a recognizable minimal CreateMove hook entry. The runtime object was obtained from the `VClient` factory, not from a proven `IClientMode` object. Thus the public VClient vtable slot must not be conflated with ClientMode's vtable.

### Consequence

The static candidate object/RVA and the live public `VClient` interface do not establish the ClientMode object or CreateMove slot. No CreateMove index is selected from this evidence. The earlier constants `kClientModeObjectRva`, `kClientModeVtableRva`, and `kCreateMoveRva` are retained only as historical research notes and must not be used to install hooks. The x64 early-return guard remains mandatory.

### CUserCmd layout

The binary contains RTTI for `CUserCmd`, but RTTI alone supplies inheritance/type identity, not member offsets. The disassembled code above does not access a proven CUserCmd instance. Consequently the provisional offsets previously recorded (`command_number=0x8`, `viewangles=0x10`, `forwardmove=0x1C`, `sidemove=0x20`, `buttons=0x28`, `mousedx=0x3C`, `mousedy=0x3E`) remain unverified and are now guarded from x64 feature access in source. No further safe source change can infer these offsets without a function known to consume a CUserCmd pointer and enough complete dataflow to identify each field.


## Reproducible local disassembly cross-check (2026-12-29)

The x64 client image from the supplied `bin(1).zip` was independently disassembled with LLVM objdump. This confirms the previous interpretation of the two static candidates without relying on the Ghidra autogenerated function names.

At `client.dll + 0x0E6C80`, the complete short function is:

```asm
push rbx
sub  rsp, 0x30
movaps [rsp+0x20], xmm6
mov  rbx, r8
movaps xmm6, xmm1
call client.dll + 0x99420
mov  rcx, rax
test rax, rax
jne  +0x0D
mov  al, 1
...
mov  rax, [rax]
mov  r8, rbx
movaps xmm1, xmm6
...
jmp  qword ptr [rax+0x770]
```

The final dispatch offset `0x770` is byte offset 1904, i.e. vtable entry 238 on x64. The routine's inputs include values in `R8` and `XMM1`, which are preserved for the final dispatch. This is strong evidence that the address is a wrapper around a different object method, not itself the final CreateMove implementation. The called helper at `+0x99420` and the object it returns still need semantic identification.

At `client.dll + 0x0D6E50`, the routine consumes values from `EDX`, `R9B`, and `XMM2`, uses a stack-local object, calls multiple global-interface vtables, and returns. Its signature and behavior are inconsistent with the assumption that this is a CreateMove entry accepting a `CUserCmd*` as the first explicit argument. It is not a valid basis for selecting a hook.

### Current x64 status after cross-check

- Candidate CreateMove RVA `0x0E6C80`: rejected as a direct hook target; it is a wrapper ending in indirect vtable dispatch at slot 238.
- Runtime public `VClient` slot 21 target RVA `0x0D6E50`: not established as ClientMode or CreateMove.
- `CUserCmd` field offsets: still unproven; source accessors stay disabled on x64.
- No hook slot, object address, or callback prototype is selected.
- No additional user capture is required for this static conclusion.

The next meaningful static target is the helper at `client.dll + 0x99420` and the construction/registration path for the object whose vtable is dispatched at byte offset `0x770`. Only after identifying that object's dynamic type can the relevant virtual method be compared with the engine's CreateMove call path.


## Correction: exact call target in the ClientMode wrapper (2026-12-29)

A byte-level recheck of the `CALL rel32` instruction at `client.dll + 0x0E6C91` found an important address transcription error in the earlier notes. The instruction bytes are `E8 8A 37 FB FF`; relative to the next instruction at RVA `0x0E6C96`, the actual destination is **RVA `0x09A420`**, not `0x099420`.

The actual target at `client.dll + 0x09A420` is only:

```asm
mov rax, qword ptr [rip + 0x55D871] ; global at client.dll + 0x5F7C98
ret
```

This is a simple global-pointer getter. It does not contain the large function body previously attributed to the call target. The separate routine beginning at RVA `0x099280` ends at `0x09942C`; RVA `0x099420` lies inside that other function's epilogue and is not the call destination.

Accordingly, the wrapper at RVA `0x0E6C80` does the following: calls the getter at `0x09A420`, receives the pointer stored at global RVA `0x5F7C98`, checks it for null, reads its first pointer (vtable), restores its saved argument registers, and tail-jumps through byte offset `0x770` (vtable slot 238). This is a more precise description of the wrapper, but the dynamic type of the returned object and the semantic name/prototype of slot 238 remain unproven.

The previous section's wording that the call target itself was a larger helper must be read as superseded by this correction. The actual getter is now established; the global's initialization/assignment cross-references and the target object's RTTI/vtable remain the next static targets. No CreateMove hook target is selected from this alone.


## RTTI identification of the object behind global RVA 0x5F7C98 (2026-12-29)

The object returned by the getter at `client.dll + 0x09A420` is now identified from the actual MSVC x64 RTTI metadata, not inferred from its call pattern.

The getter reads global pointer RVA `0x5F7C98`. The constructor/destructor vftable group associated with the object's primary vftable at RVA `0x407728` has a Complete Object Locator at RVA `0x535600`. Its TypeDescriptor RVA is `0x5DDF90`, whose decorated name is:

```
.?AVC_BasePlayer@@
```

The associated ClassHierarchyDescriptor contains 16 base-class entries, including:
- `C_BasePlayer`
- `C_BaseCombatCharacter`
- `C_BaseFlex`
- `C_BaseAnimatingOverlay`
- `C_BaseAnimating`
- `C_BaseEntity`
- `IClientEntity`
- `IClientUnknown`
- `IHandleEntity`
- `IClientRenderable`
- `IClientNetworkable`
- `IClientThinkable`
- `IModelLoadCallback`
- `IHasLocalToGlobalFlexSettings`
- `CGameEventListener`
- `IGameEventListener2`

The setter cross-reference at `client.dll + 0x09B93F` stores `RBX - 0x10` into the same global. Its paired cleanup path compares the same global against the object being destroyed and clears it. Together with the RTTI, this establishes that the global is a lifecycle-tracked **C_BasePlayer instance** (the `-0x10` adjustment is consistent with a secondary base-subobject pointer), not a `ClientModeCSNormal` object.

### Definitive correction to the ClientMode investigation

The wrapper at `client.dll + 0x0E6C80` reads the current `C_BasePlayer*` from global RVA `0x5F7C98` and tail-dispatches through that player's vtable at slot 238. It is therefore a player-object virtual call, **not a ClientMode/CreateMove entry**. The earlier hypothesis that this global getter might lead to ClientMode is rejected.

This closes the investigation branch through `0x5F7C98`: it is useful evidence about local-player lifecycle and a C_BasePlayer virtual method, but it does not locate ClientMode. No hook target or CUserCmd signature is derived from it. The x64 hook guard remains mandatory.

### Revised next target

Search the actual ClientMode RTTI/vftable construction and factory/global registration independently, rather than following the local-player global. For `CUserCmd`, continue from known command-processing call sites and trace field accesses only after the argument is proven to be a CUserCmd pointer.


## RTTI cross-reference revalidation against the supplied PE image (2026-12-29)

The x64 `client.dll` from `bin(1).zip` was re-opened and the TypeDescriptor RVA references were scanned directly in the raw PE bytes. The expected references are present:

| TypeDescriptor RVA | Raw file references |
|---|---|
| `ClientModeCSNormal` `0x5E6398` | `0x54C55C`, `0x54C5C0`, `0x54C5F4` |
| `ClientModeShared` `0x5E1A58` | `0x53CAFC`, `0x53CB58`, `0x53CBDC` |
| `IClientMode` `0x5E1A30` | `0x53CA84`, `0x53CAC8` |
| `CUserCmd` `0x5DFD20` | `0x5340BC`, `0x534100` |

This independently confirms that the RTTI metadata for all four types is present in the exact supplied x64 image and that the previously recorded descriptor RVAs are consistent with the raw file. These raw references are metadata references, not proof of live object addresses or field offsets.

The RTTI establishes the ClientMode inheritance hierarchy and the existence of CUserCmd as a type, but it does not expose a constructor path that can be safely followed to a live ClientMode object from the evidence currently available. Nor does it reveal CUserCmd member offsets. The runtime vtable capture from build #166 covers public interfaces only; it did not capture a ClientMode object or a CUserCmd instance.

### Result of this pass

- ClientMode RTTI metadata: revalidated against the exact supplied PE.
- ClientMode runtime object/global: still not identified.
- CreateMove virtual slot: still not identified.
- CUserCmd member offsets: still not identified.
- No new hook candidate is justified by this pass.

The next useful evidence must come from a proven call site that constructs or retrieves the `ClientModeCSNormal` object, or a command-processing function whose argument is independently shown to be a `CUserCmd*`. Merely finding more RTTI references cannot close either ABI question. The x64 hook and field-access guards remain in force.


## Build fingerprint gate moved ahead of interface discovery (2026-12-29)

The x64 resolver previously queried public interfaces from client/engine/VGUI modules before validating the `client.dll` fingerprint. Although it did not install hooks, invoking a factory on an unknown game build is unnecessary exposure to version-specific code. The exact PE fingerprint is now checked before any game-provided interface factory is called.

The PE header check is also bounded:
- the DOS header must be readable;
- `e_lfanew` must be positive, at least the DOS header size, and no greater than 1 MiB;
- the complete NT header must be readable before fields are inspected;
- machine, optional-header magic, timestamp and image size must all match the known x64 image.

This is a meaningful fail-closed improvement: unsupported client builds are rejected before interface discovery, rather than after it. Supported build discovery continues only for the exact fingerprint already analyzed. The x64 hook guard and safe-mode exit remain unchanged.


## Full entity SDK quarantine on x64 (build #199)

A wider source audit found that guarding only the generic netvar macros and the entity-list interface was insufficient. `Entity.h` still exposed numerous legacy x86 virtual calls directly: networkable/animating subobjects, ClientClass/index access, player/weapon classification, bone setup, model updates, network notifications, weapon accuracy methods, animation updates, absolute transforms, and movement-type reads.

These entry points are now explicitly fail-closed on `_WIN64`. They return neutral values or no-op without dereferencing legacy vtable slots or object offsets. The original x86 paths remain in the `#else` branches. The generic `NETVAR`, `NETVAR_PTR`, and `OFFSET` accessors are likewise quarantined on x64, and `IClientEntityList::get_client_entity` returns null until its native slot and ABI are proven.

This closes a broad class of accidental x64 memory access across the SDK rather than guarding only the currently known call sites. It is intentionally not described as restoring entity support: entity-dependent x64 features remain unavailable until the actual Source x64 layouts and virtual method contracts are recovered.
