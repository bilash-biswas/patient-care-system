# PatientCare — Enterprise Multi-Branch Hospital ERP Platform

**PatientCare** is a full-stack, multi-branch **Hospital ERP & Healthcare Information Management System (HIMS)** built as a clean monorepo across four synchronized targets and a **17-module `.NET 9` Modular Monolith** backend:

1. **ASP.NET Core `.NET 9` Modular Monolith Backend** ([`backend/`](./backend) & [`src/`](./src)) — **17 isolated ERP modules** (45 `.NET` projects), dedicated PostgreSQL schemas, Transactional Outbox event bus, 12-role granular RBAC, `X-Branch-Id` multi-tenancy, AES-256-GCM PII encryption, QuestPDF clinical/billing PDFs, Stripe webhooks, HL7 FHIR R4, Hangfire, Redis, and SignalR hubs.
2. **Next.js 16 ERP Web Portal** ([`web/`](./web)) — **32 routes** including **15 full Hospital ERP workspaces**, a unified Hospital ERP Command Center, multi-branch top-bar switcher, permission-filtered navigation, real-time SignalR queue/notifications, and Vitest + React Testing Library automated tests.
3. **Electron.js Hospital Desktop Workstation** ([`desktop/`](./desktop)) — Cross-platform Windows / macOS / Linux desktop app embedding the `web/` Next.js 16 standalone server with frameless `DesktopTitleBar`, runtime Hospital Server URL configuration + live `/health` probe, OS-encrypted `safeStorage` vault (DPAPI / Keychain), System Tray + native OS clinical alerts, direct/silent printing + native PDF save, `Ctrl+K` Command Palette, and HIPAA idle auto-lock screen.
4. **Flutter Mobile Clinical & Patient ERP Companion** ([`mobile/`](./mobile)) — Cross-platform Android & iOS app with **10 Hospital ERP screens** (Hub + 9 clinical/patient ERP workspaces) alongside legacy portal features, 12-role routing, multi-branch `X-Branch-Id`, live SignalR `/hubs/queue`, idempotent FEFO dispensing & billing, hardware-backed secure storage, and 22 automated unit & screen widget tests.

---

## Architecture Overview

```mermaid
flowchart LR
    WEB["Next.js 16 ERP Web Portal\n(32 Routes · 15 ERP Workspaces)"] -->|"Bearer JWT + X-Branch-Id + Idempotency-Key"| API["ASP.NET Core .NET 9 Host\n(45 Projects · 17 Modules)"]
    DSK["Electron Desktop Workstation\n(Embedded Next.js 16 · Tray · Print · Vault)"] -->|"Bearer JWT + X-Branch-Id + Idempotency-Key"| API
    MOB["Flutter Mobile ERP Companion\n(10 ERP Screens + Portal)"] -->|"Bearer JWT + X-Branch-Id + Idempotency-Key"| API
    WEB <-->|"SignalR /hubs/queue · /hubs/notifications · /hubs/chat"| API
    MOB <-->|"SignalR /hubs/queue · /hubs/notifications · /hubs/chat"| API
    API --> PG[("PostgreSQL 15\n17 Isolated Schemas")]
    API --> REDIS[("Redis Cache")]
    API --> HF["Hangfire Workers"]
    PG -->|"Transactional Outbox"| BUS["AuditSinkService Outbox Bus"]
    BUS -->|"InvoicePaid"| OPD["OPD Prepaid Auto-Confirm"]
    BUS -->|"InvoicePaid"| GL["Finance Double-Entry GL"]
    BUS -->|"Critical Lab / Rad"| HUB["Real-Time Clinical Alerts"]
    STRIPE["Stripe Webhooks"] -->|"HMAC-SHA256 + Idempotent"| API
    PACS["Orthanc DICOM / OHIF"] <-->|"StudyInstanceUID"| API
```

---

## 17-Module Hospital ERP Feature Matrix

| Phase | Module | Backend API Prefix | Web Portal | Mobile App | Key Capabilities |
| :--- | :--- | :--- | :---: | :---: | :--- |
| **Phase 1 — Kernel** | **Identity, Branches & 12-Role RBAC** | `/api/v1/branches`, `/api/v1/rbac`, `/api/v1/staff` | `/erp/admin` | Branch Switcher & 12-Role Router | Multi-branch hierarchy, cost-center departments, staff profiles, 12 Hospital ERP roles, granular `[HasPermission]` claims |
| **Phase 1 — Kernel** | **Global Patient MPI** | `/api/v1/patients` | `/erp/patients` | `/erp/patients` | Enterprise Global MRN (`HSP-YYYY-XXXXXX`), AES-256-GCM National ID encryption, MRN lookup, duplicate merge, allergies & consents |
| **Phase 1 — Kernel** | **Audit, PHI Access & Break-Glass** | `/api/v1/audit` | `/erp/fhir` | Logged automatically | Immutable audit trail, HIPAA PHI access logs, emergency Break-Glass override, Transactional Outbox processor |
| **Phase 2 — Core HIMS** | **Outpatient (OPD) & Live Queue** | `/api/v1/opd` | `/erp/opd` | `/erp/opd` | SignalR `/hubs/queue` live board, P1–P3 walk-in check-in, doctor schedules & leaves, live slot booking, prepaid auto-confirm |
| **Phase 2 — Core HIMS** | **Clinical EMR & e-Rx** | `/api/v1/clinical` | `/erp/clinical` | `/erp/clinical` | Encounters, auto-BMI vitals, SOAP draft/sign & immutable addenda, ICD-10 search/diagnoses, allergy-checked e-Rx + QuestPDF |
| **Phase 2 — Core HIMS** | **Pharmacy FEFO Inventory** | `/api/v1/pharmacy` | `/erp/pharmacy` | `/erp/pharmacy` | Drug formulary, lot/batch tracking, FEFO idempotent dispensing with severe allergy override, expiry/low-stock alerts, refills |
| **Phase 2 — Core HIMS** | **Laboratory LIS** | `/api/v1/lab` | `/erp/laboratory` | `/erp/laboratory` | LOINC catalog & age/gender reference ranges, multi-test orders, barcode sample collect/receive, auto-flagged results, verify/amend + PDF |
| **Phase 2 — Core HIMS** | **Billing & Revenue Cycle** | `/api/v1/billing` | `/erp/billing` | `/erp/billing` | Charge Master tariffs, itemized invoices, discounts, refunds, idempotent payments, Stripe PaymentIntent + webhook, cashier shifts + PDF |
| **Phase 3 — Acute** | **Inpatient (IPD) & eMAR** | `/api/v1/ipd` | `/erp/ipd` | `/erp/ipd` | Visual Ward & Bed census map, admit/transfer/housekeeping clean, eMAR charting, shift nursing notes, discharge summary + PDF |
| **Phase 3 — Acute** | **Emergency (ER) ESI 1–5** | `/api/v1/er` | `/erp/emergency` | `/erp/emergency` | Acuity-sorted ESI 1–5 tracking board, known & unknown ("John Doe") trauma arrival, triage vitals, MPI identity link, seamless ER→IPD |
| **Phase 3 — Acute** | **Radiology RIS / PACS** | `/api/v1/radiology` | `/erp/radiology` | `/erp/radiology` | Modality catalog, accession orders, Orthanc DICOM `StudyInstanceUID` & OHIF launch, critical finding alerts, signed reports/addenda + PDF |
| **Phase 3 — Interop** | **HL7 FHIR R4** | `/fhir/r4/*` | `/erp/fhir` | Backend-backed | `CapabilityStatement` (`/fhir/r4/metadata`) and authenticated `Patient/{id}/$everything` clinical bundle (`application/fhir+json`) |
| **Phase 4 — Enterprise** | **Finance Double-Entry GL** | `/api/v1/finance` | `/erp/finance` | Web Back-Office | Chart of Accounts, balanced journal posting (`DR == CR`), automated Outbox revenue/payroll/AP journals, Trial Balance, P&L, fiscal period close |
| **Phase 4 — Enterprise** | **Insurance & TPA Claims** | `/api/v1/insurance` | `/erp/insurance` | Web Back-Office | Payer master, patient policies, pre-authorizations, co-pay split claims, GL-linked remittance settlement |
| **Phase 4 — Enterprise** | **Procurement & Supply Chain** | `/api/v1/procurement` | `/erp/procurement` | Web Back-Office | Vendors, Purchase Requisitions (PR) → Purchase Orders (PO) → 3-way matched GRN with automated AP accrual GL entries |
| **Phase 4 — Enterprise** | **Biomedical Assets (CMMS)** | `/api/v1/assets` | `/erp/assets` | Web Back-Office | Equipment registry, calibration & preventive maintenance compliance alerts, breakdown/PM work orders with GL cost posting |
| **Phase 4 — Enterprise** | **HR, Shift Roster & Payroll** | `/api/v1/hr` | `/erp/hr` | Web Back-Office | Shift templates, leave-aware staff roster, compensation profiles, monthly payroll run generation & GL-linked approval |

> **Legacy Portal Continuity:** All original clinic portal capabilities — Auth (JWT + refresh token rotation), Patients, Doctors, Nurses, Appointments, Medical Records, Prescriptions, Real-time SignalR Chat (`ChatHub`), Push Notifications (`NotificationHub`), and CSV Reports — remain fully operational alongside the Hospital ERP modules.

---

## Technology Stack

| Layer | Technologies |
| :--- | :--- |
| **Backend API** | `.NET 9`, ASP.NET Core, Entity Framework Core 9 (`Npgsql`), PostgreSQL 15, Redis (`StackExchange.Redis`), SignalR, Hangfire, AutoMapper, QuestPDF, `Stripe.net`, AES-256-GCM (`System.Security.Cryptography`) |
| **Web Portal** | Next.js 16 (App Router & Turbopack), React 19, TypeScript 5, Tailwind CSS 4, Redux Toolkit, Axios, `@microsoft/signalr`, Lucide React, Framer Motion |
| **Desktop App** | Electron 35, TypeScript 5, `electron-builder` (NSIS / Portable / DMG / AppImage), OS `safeStorage` (DPAPI / Keychain), System Tray, Native Printing, embedded Next.js 16 standalone server |
| **Mobile App** | Flutter (Dart `^3.8.0`), Riverpod 2.5, GoRouter 14, Dio 5.4, `signalr_core`, `flutter_secure_storage`, GetIt, Freezed / Equatable |
| **Testing & QA** | xUnit, `WebApplicationFactory`, NetArchTest, Vitest 3, React Testing Library, `jsdom`, `flutter_test`, GitHub Actions CI |
| **Infrastructure** | Docker & Docker Compose, PostgreSQL 15 Alpine, Redis 7 Alpine, optional Orthanc DICOM PACS (`--profile pacs`) |

---

## Repository Structure

```text
PatientManagementSystem/
├── backend/                          # ASP.NET Core .NET 9 host, SignalR hubs, legacy API, Program.cs
├── src/
│   ├── BuildingBlocks/               # SharedKernel, Security (RBAC), Infrastructure (Outbox, AES-GCM, QuestPDF)
│   └── Modules/                      # 17 isolated ERP modules (*.Contracts + *.Module + EF Migrations)
│       ├── Identity/   Patients/   Audit/       Outpatient/   Clinical/   Pharmacy/
│       ├── Laboratory/ Billing/    Ipd/         Emergency/    Radiology/  Fhir/
│       └── Finance/    Insurance/  Procurement/ Assets/       Hr/
├── tests/                            # ArchitectureTests, Phase1–Phase4Tests, E2ETests (HTTP + Postgres 15)
├── PatientManagementSystem.Tests/    # Legacy service unit test suite (91 tests)
├── web/                              # Next.js 16 ERP Web Portal + Desktop Workstation components + Vitest/RTL
├── desktop/                          # Electron 35 TypeScript Desktop Shell, IPC preload, tray, standalone packager
├── mobile/                           # Flutter Clinical & Patient ERP Companion + unit/widget tests
├── .github/workflows/ci.yml          # Automated CI for Backend, Web, and Mobile
├── docker-compose.yml                # PostgreSQL, Redis, .NET 9 API, Next.js Web, optional Orthanc PACS
└── .env.example                      # Safe configuration template (DB, JWT, AES-256-GCM key, Stripe, PACS)
```

---

## Quick Start

### Option A — Full Docker Stack (Recommended)

1. Copy the environment template and configure your local values (`POSTGRES_PASSWORD`, `JWT_SECRET`, `FIELD_ENCRYPTION_KEY`, optional `STRIPE_*`):
   ```powershell
   Copy-Item .env.example .env
   ```
2. Launch PostgreSQL, Redis, the `.NET 9` API, and the Next.js Web Portal:
   ```powershell
   docker compose up -d --build
   ```
   *(Optional)* Include the **Orthanc DICOM PACS** container for Radiology imaging workflows:
   ```powershell
   docker compose --profile pacs up -d --build
   ```
3. Access the running services:
   - **Next.js ERP Web Portal:** `http://localhost:3000`
   - **API Health Check:** `http://localhost:5278/health`
   - **Swagger / OpenAPI (Development):** `http://localhost:5278`
   - **Hangfire Dashboard (Admin JWT):** `http://localhost:5278/hangfire`
   - **HL7 FHIR R4 Metadata:** `http://localhost:5278/fhir/r4/metadata`

### Option B — Local Developer Launch

1. **Database & Redis:**
   ```powershell
   docker compose up -d db redis
   ```
2. **Backend (`.NET 9`):**
   ```powershell
   cd backend
   dotnet run
   ```
3. **Web Frontend (`Next.js 16`):**
   ```powershell
   cd web
   npm install
   npm run dev
   ```
4. **Electron Desktop Workstation (`Windows / macOS / Linux`):**
   - **Development mode** (starts against running `web` on `http://localhost:3000`):
     ```powershell
     cd desktop
     npm install
     npm run dev
     ```
   - **Package Windows `.exe` installer & portable build** (bundles `web/.next/standalone` automatically):
     ```powershell
     cd desktop
     npm run dist:win
     ```
     Outputs `desktop/release/PatientCare Hospital ERP Setup 1.0.0.exe` and portable `PatientCare Hospital ERP 1.0.0.exe`.
5. **Flutter Mobile App (`Android / iOS`):**
   ```powershell
   cd mobile
   flutter pub get
   flutter run
   ```
   - Android Emulator connects automatically to `http://10.0.2.2:5278/api`.
   - For a physical device on your LAN, pass `--dart-define`:
     ```powershell
     flutter run --dart-define=API_BASE_URL=http://<YOUR_PC_LAN_IP>:5278/api
     ```
   - Build a local Android APK:
     ```powershell
     flutter build apk --debug
     # or release:
     flutter build apk --release
     ```

### Default Development Seed Account
In `Development` mode (when no Admin exists yet), `SeedData` provisions an initial administrator (`SeedSettings:AdminEmail` / `SeedSettings:AdminPassword`):
- **Email:** `admin@hospital.com`
- **Password:** `Admin@123` *(override via `.env` / user-secrets before any non-local deployment)*

---

## Automated Testing & CI/CD

All four targets have automated test suites wired into [`.github/workflows/ci.yml`](./.github/workflows/ci.yml) (**175 automated tests**, `0` warnings, `0` errors):

| Layer | Command | Coverage |
| :--- | :--- | :--- |
| **Backend (`.NET 9` — 7 Test Projects)** | `dotnet test PatientManagementSystem.sln --configuration Release --filter "Category!=Postgres"` | **119 tests:** 91 legacy service unit tests, 4 Modular Monolith architecture tests, 20 Phase 1–4 ERP integration tests, and 4 real ASP.NET Core HTTP E2E tests (including 24-endpoint mobile sync) |
| **Backend Live PostgreSQL 15 Migrations** | `dotnet test tests/HospitalErp.E2ETests/HospitalErp.E2ETests.csproj --configuration Release --filter "Category=Postgres"` | Applies all 17 EF Core schema migrations against live PostgreSQL 15 (`TEST_POSTGRES_CONNECTION`) and executes round-trip assertions in CI |
| **Web Portal (`Next.js 16` + Vitest + RTL)** | `cd web && npm test && npx tsc --noEmit && npm run lint && npm run build` | **26 tests** across 7 suites (API interceptors & `Idempotency-Key`, Redux `authSlice`/`erpSlice`, `ErpPrimitives`, RBAC `Sidebar`, `ErpCommandCenter`, Wide Executive Admin Panel, and Desktop Workstation components) + TypeScript, ESLint 9, and 32-route Turbopack production build |
| **Desktop Shell (`Electron 35` + Vitest)** | `cd desktop && npm run typecheck && npm test && npm run build:electron` | **8 tests** across 3 suites (`config-store.test.ts`, `ipc-helpers.test.ts`, `next-server.test.ts`) verifying server URL validation, encrypted `safeStorage` secrets, zoom clamping, hardware telemetry, ephemeral port allocation, and standalone server resolution |
| **Mobile App (`Flutter`)** | `cd mobile && flutter analyze && flutter test` | **22 tests** across 3 suites (`core_test.dart`, `erp_sync_test.dart`, `erp_screens_test.dart`) verifying validators, 12-role routing, RBAC, wire-contract sync fixes, `ErpContextNotifier`, and full ERP screen widget tests |
