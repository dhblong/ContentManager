# Content Manager

> **Tiếng Việt** | [English](#english)

Content Manager là ứng dụng desktop quản lý nội dung website, hướng tới quản
lý bài viết và media, SEO, quy trình xuất bản, nhiều website và hỗ trợ sáng tạo
nội dung bằng AI.

Repository có shell WPF với các module Settings và xác thực một chủ sở hữu.
Giao diện ứng dụng chỉ hỗ trợ tiếng Việt; ngôn ngữ nội dung website vẫn có thể
được chọn riêng.
Settings lưu cấu hình nghiệp vụ qua Cloudflare D1 REST API; Auth dùng DPAPI
cho hồ sơ bảo mật/audit cục bộ. Kết nối MySQL/MariaDB của từng website chỉ
hỗ trợ lưu cấu hình và kiểm tra kết nối; mật khẩu được lưu trong Windows
Credential Manager. Các module xử lý nội dung, gọi AI, xuất bản và lưu trữ bên
ngoài vẫn đang trong kế hoạch triển khai.

Cấu hình D1 được nạp vào `SettingsStore` singleton khi khởi động và truy cập
qua `IConfigurationCenter`; ứng dụng không tự động kiểm tra hoặc làm mới cấu
hình định kỳ. Khởi động lại ứng dụng để nạp thay đổi từ client khác. Appearance
và log preferences vẫn nằm trong AppData.

## Công nghệ

- .NET 11 và WPF
- MVVM với CommunityToolkit.Mvvm
- Clean Architecture và Module Monolith
- Cloudflare D1 REST API qua repository Infrastructure (chưa dùng EF Core)
- MySqlConnector cho kiểm tra kết nối MySQL/MariaDB của website
- Microsoft.Extensions.Hosting và Dependency Injection
- Serilog
- xUnit

## Cấu trúc hiện tại

```text
ContentManager.slnx
├── src/
│   ├── ContentManager.Domain/
│   ├── ContentManager.Application/
│   ├── ContentManager.Controllers/
│   ├── ContentManager.Crawler/
│   ├── ContentManager.Infrastructure/
│   ├── ContentManager.UI/
│   └── ContentManager.Presentation/   # WPF desktop host
└── tests/
    └── ContentManager.UnitTests/
```

`ContentManager.Presentation` hiện đảm nhiệm vai trò desktop host trong
`AGENTS.md` (tài liệu gọi project này là `ContentManager.Desktop`).

### Vai trò các project

| Project | Trách nhiệm |
| --- | --- |
| `ContentManager.Domain` | Mô hình và quy tắc miền; không phụ thuộc các layer khác. |
| `ContentManager.Application` | Use case, workflow và hợp đồng ứng dụng. |
| `ContentManager.Controllers` | Façade điều phối giữa UI và Application. |
| `ContentManager.Crawler` | BFS crawler, chuẩn hóa URL, phân tích HTML và mô hình kết quả. |
| `ContentManager.Infrastructure` | Tích hợp persistence, repository và dịch vụ bên ngoài. |
| `ContentManager.UI` | Thư viện WPF cho style, control và thành phần giao diện dùng lại. |
| `ContentManager.Presentation` | WPF desktop host, shell, view và ViewModel. |
| `ContentManager.UnitTests` | Project xUnit cho kiểm thử đơn vị. |

## Tính năng và tiến độ module

| Module | Tiến độ | Đã có | Chưa có |
| --- | --- | --- | --- |
| Desktop / UI | Nền tảng đã chạy | WPF shell, giao diện tiếng Việt, Settings, toast và dashboard crawler. | Các màn hình nghiệp vụ nội dung hoàn chỉnh. |
| Settings | Các luồng cài đặt chính đã triển khai | Cấu hình D1, nhập/xuất JSON, lưu bí mật cục bộ; cấu hình kết nối MySQL/MariaDB theo website và kiểm tra kết nối. | Kết nối website hiện chỉ chạy `SELECT 1`, chưa đọc/ghi nội dung website. |
| Auth | Đã triển khai xác thực chủ sở hữu cục bộ | Đăng nhập mỗi lần khởi động, PBKDF2, lưu hồ sơ/audit bằng DPAPI, khóa ứng dụng và giới hạn đăng nhập sai. | Người dùng, vai trò và phân quyền nhiều tài khoản. |
| Crawler | Hoàn tất phạm vi Sprint 1–4 | BFS, URL cùng website, HTML thô, SEO cơ bản, liên kết, issue và job lưu ở D1; tiếp tục, tìm kiếm/phân trang, snapshot, quét nhiều website tuần tự và lịch opt-in. | Sitemap, JavaScript rendering và quét website ngoài phạm vi. |
| SEO | Một phần nằm trong Crawler | Phân tích metadata và phát hiện một số vấn đề SEO khi crawl. | Module SEO riêng, sitemap, redirect và schema. |
| Content | Chưa triển khai | Chưa có luồng nghiệp vụ hoàn chỉnh. | Bài viết, trang, danh mục, tag và bình luận. |
| Media / Storage | Cấu hình có, tích hợp chưa hoàn chỉnh | Có cấu hình nhà cung cấp lưu trữ. | Quản lý media và luồng upload/download hoàn chỉnh. |
| AI | Cấu hình có, workflow chưa triển khai | Có thể lưu cấu hình nhà cung cấp. | Tạo, viết lại, dịch và các workflow AI. |
| Publish | Chưa triển khai | Dữ liệu cấu hình cũ vẫn được giữ để tương thích. | Workflow xuất bản trực tiếp lên website. |
| Tests | Unit tests đang được mở rộng | Có xUnit cho Settings, Auth và Crawler. | IntegrationTests và TestCommon chưa có trong solution. |

Crawler chỉ tải HTML thô, bỏ qua sitemap và không render JavaScript. Quét thủ
công chỉ bắt đầu khi người dùng bấm nút; lịch tự động mặc định tắt và chỉ chạy
sau khi người dùng bật, lưu lịch rõ ràng.

## Kiến trúc mục tiêu

```text
Desktop
    ↓
Controllers
    ↓
Application
    ↓
Domain

Infrastructure
    ↓
Application
    ↓
Domain

Tests → các layer cần kiểm thử
```

- **Domain** là lõi và không tham chiếu WPF, EF Core hay Infrastructure.
- **Presentation/UI** chỉ xử lý hiển thị và trạng thái giao diện; không chứa
  nghiệp vụ hoặc truy cập dữ liệu trực tiếp.
- **Controllers** điều phối use case, không truy cập EF Core hoặc SQL.
- **Infrastructure** triển khai repository và tích hợp công nghệ.
- Mọi thao tác dữ liệu đi qua repository; database là nguồn dữ liệu chuẩn.
- Memory/cache dùng cho tốc độ và runtime state, không thay thế dữ liệu bền
  vững hoặc quy tắc nghiệp vụ.

Chi tiết kiến trúc và quy tắc phát triển nằm trong [AGENTS.md](./AGENTS.md);
nguyên tắc thiết kế giao diện nằm trong [DESIGN.md](./DESIGN.md).

### Các phần đang được định hướng

Theo `AGENTS.md`, cấu trúc dự kiến sẽ mở rộng thêm:

- Contracts, Abstractions và SharedKernel
- Memory layer cho cache, session, UI/workspace state và event bus
- Các module Content, Media, SEO, Publish, Auth và AI
- IntegrationTests và TestCommon

Các thành phần trên chưa được tạo trong solution hiện tại.

## Bắt đầu

### Yêu cầu

- Windows (ứng dụng WPF)
- .NET 11 SDK
- VS Code với C# Dev Kit hoặc C# extension nếu cần debug trong VS Code

### Cấu hình Cloudflare D1

Nhập Cloudflare AccountId trong Settings → Nâng cao; giá trị được lưu trong
`%AppData%\ContentManager\settings.json`. API token lưu riêng trong Windows
Credential Manager và cần quyền D1 Read cùng D1 Write. Biến môi trường
`CloudflareD1__AccountId` cũ vẫn được hỗ trợ và tự chuyển vào cài đặt local.
Khi khởi động hoặc kiểm tra kết nối, ứng dụng tìm database `content_manager`
trong tài khoản; nếu chưa có thì tự tạo. Ứng dụng cũng tự tạo hai bảng
`system_settings` và `settings_state` nếu thiếu.

Toàn bộ cấu hình ứng dụng, gồm cấu hình chung, giao diện, nhật ký, AI, xuất bản,
lưu trữ, bảo mật và website, được lưu trong D1. Cloudflare AccountId được lưu
trong settings.json local; API token cùng các khóa truy cập AI, xuất bản và lưu
trữ được lưu trong Windows Credential Manager. Cấu hình host/cổng/database/tài
khoản của kết nối website được lưu trong hồ sơ website ở D1; mật khẩu database
website được lưu riêng trong Windows Credential Manager và không nằm trong tệp
sao lưu.

### Xác thực và lưu trữ bảo mật

Lần chạy đầu tiên yêu cầu tạo master password; các lần sau yêu cầu đăng nhập
trước khi mở shell. Mật khẩu được xác minh bằng PBKDF2-SHA256, không lưu dạng
plain text. Hồ sơ bảo mật và tối đa 500 bản ghi audit được mã hóa bằng DPAPI
trong `%AppData%\ContentManager\Security\security.dat`. Màn hình đăng nhập luôn
xuất hiện mỗi lần khởi động; không tự đăng nhập bằng ticket.
Thiết kế này là lưu trữ cục bộ theo lựa chọn của dự án, không dùng các bảng
`SECURITY_PROFILE`/`SECURITY_AUDIT_LOG` trong D1.

Có thể khóa ứng dụng thủ công hoặc tự động sau 5, 10, 15, 30 phút; tùy chọn
Never sẽ tắt tự động khóa. Các tùy chọn, đổi master password và security log
nằm trong Settings → Security. Sau 5 lần nhập sai liên tiếp, đăng nhập tạm
thời bị giới hạn: bắt đầu 30 giây, tăng dần theo số lần sai và tối đa 5 phút.

### Build

```powershell
dotnet build ContentManager.slnx
```

### Test

```powershell
dotnet test tests\ContentManager.UnitTests\ContentManager.UnitTests.csproj
```

UnitTests có các kiểm tra Settings và các luồng xác thực chính. Test chưa được
tự động chạy trong quá trình build theo quy ước của repository.

### Chạy và debug

Mở repository trong VS Code và nhấn **F5**, chọn cấu hình
**Content Manager (WPF)**. Task build được chạy trước khi debugger khởi động.
Các task build và test cũng có thể chạy từ **Terminal → Run Task**.

## Nguyên tắc phát triển

- Giữ UI không chứa business logic hoặc data access.
- Domain không phụ thuộc framework hoặc hạ tầng.
- Dùng repository cho thao tác database; không truy cập DbContext từ UI hoặc
  Controllers.
- Ưu tiên giao tiếp giữa module qua event và abstraction thay vì tham chiếu
  trực tiếp.
- Dùng soft delete; không xóa cứng entity.
- Thay đổi runtime state cần có chiến lược cache, cleanup, logging và test.

---

<a id="english"></a>

## English

Content Manager is a desktop application for website content management,
including articles and media, SEO, publishing workflows, multiple websites,
and AI-assisted content creation.

This repository contains a WPF shell with Settings, single-owner
authentication, and a website crawler. Settings stores business configuration
through the Cloudflare D1 REST API; Auth uses DPAPI for its local
security-profile/audit store and requires password entry at every application
startup. Per-website MySQL/MariaDB connections can be configured and tested;
passwords are stored in Windows Credential Manager. Article workflows, AI
execution, publishing, and external storage integrations remain planned work.
The application interface is Vietnamese-only; website content language can be
selected separately.

D1 configuration is loaded into the singleton `SettingsStore` at startup and
exposed through `IConfigurationCenter`. The app does not check for or reload
runtime configuration periodically; restart the app to load changes made by
another client. Appearance and log preferences remain in AppData.

### Technology

- .NET 11 and WPF
- MVVM with CommunityToolkit.Mvvm
- Clean Architecture and a modular monolith
- Cloudflare D1 REST API through an Infrastructure repository (EF Core is not
  used for D1)
- MySqlConnector for MySQL/MariaDB connection tests
- Microsoft.Extensions.Hosting and dependency injection
- Serilog
- xUnit

### Current projects

| Project | Responsibility |
| --- | --- |
| `ContentManager.Domain` | Domain model and rules; independent of other layers. |
| `ContentManager.Application` | Use cases, workflows, and application contracts. |
| `ContentManager.Controllers` | Facade coordinating the UI and Application layer. |
| `ContentManager.Crawler` | BFS crawling, URL normalization, HTML parsing, and crawl models. |
| `ContentManager.Infrastructure` | Persistence, repositories, and external integrations. |
| `ContentManager.UI` | Reusable WPF styles, controls, and UI components. |
| `ContentManager.Presentation` | WPF desktop host, shell, views, and ViewModels. |
| `ContentManager.UnitTests` | xUnit unit test project. |

`ContentManager.Presentation` currently fills the desktop-host role described
in `AGENTS.md` as `ContentManager.Desktop`.

Most projects remain scaffolds; Settings, Auth, and the crawler have
implemented workflows. The crawler fetches raw HTML only, stays on the same
website, ignores sitemaps, analyzes SEO metadata, and stores jobs, URLs, links,
and issues in Cloudflare D1. The dashboard supports resuming jobs, URL search
and pagination, issue/link browsing, snapshot comparison, and sequential
multi-website crawls. Manual crawls start only after the user clicks a button;
scheduling is off by default and runs only after the user explicitly enables
and saves it. JavaScript rendering is not supported. Article workflows, AI
execution, publishing, and external storage integrations remain planned work.

### Module implementation status

| Module | Status | Implemented | Not implemented |
| --- | --- | --- | --- |
| Desktop / UI | Foundation available | WPF shell, Vietnamese UI, Settings, toast notifications, and crawler dashboard. | Complete content-management screens. |
| Settings | Main workflows implemented | D1 configuration, JSON import/export, local secrets, and per-website MySQL/MariaDB connection configuration and test. | Website DB access currently runs only `SELECT 1`; it does not read or write website content. |
| Auth | Local owner authentication implemented | Sign-in at every startup, PBKDF2, DPAPI-protected profile/audit data, app locking, and failed-login throttling. | Multi-user accounts, roles, and permissions. |
| Crawler | Sprint 1–4 scope implemented | BFS, same-site raw HTML crawl, basic SEO analysis, links/issues/jobs stored in D1, resume, URL search/pagination, snapshots, sequential multi-site crawling, and opt-in scheduling. | Sitemap parsing, JavaScript rendering, and external-site crawling. |
| SEO | Partial, through Crawler | Metadata analysis and selected SEO issue detection during crawls. | A standalone SEO module, sitemaps, redirects, and schema management. |
| Content | Not implemented | No complete content workflow yet. | Articles, pages, categories, tags, and comments. |
| Media / Storage | Configuration only | Storage-provider settings are available. | Complete media management and upload/download workflows. |
| AI | Configuration only | Provider settings can be stored. | Content generation, rewriting, translation, and other AI workflows. |
| Publish | Not implemented | Legacy provider settings are retained for compatibility. | Direct publishing workflows. |
| Tests | Unit tests in progress | xUnit coverage for Settings, Auth, and Crawler. | IntegrationTests and TestCommon projects. |

The website database connection test only opens the connection and executes
read-only `SELECT 1`; it does not read or modify website content.

### Target architecture

```text
Desktop → Controllers → Application → Domain
Infrastructure → Application → Domain
Tests → layers under test
```

- **Domain** is the core and must not reference WPF, EF Core, or Infrastructure.
- **Presentation/UI** handles display and UI state only; it must not contain
  business logic or access data directly.
- **Controllers** coordinate use cases and must not access EF Core or SQL.
- **Infrastructure** implements repositories and technology integrations.
- Database operations go through repositories; the database remains the source
  of truth.
- Memory and cache improve runtime performance but do not replace persistent
  data or business rules.

See [AGENTS.md](./AGENTS.md) for architecture and development rules, and
[DESIGN.md](./DESIGN.md) for UI design principles.

### Planned components

The architecture guide also describes components not yet present in the
solution:

- Contracts, Abstractions, and SharedKernel
- A Memory layer for cache, sessions, UI/workspace state, and event publishing
- Content, Media, SEO, Publish, Auth, and AI modules
- IntegrationTests and TestCommon

### Getting started

#### Requirements

- Windows (WPF application)
- .NET 11 SDK
- VS Code with C# Dev Kit or the C# extension for debugging in VS Code

#### Configure Cloudflare D1

Enter the Cloudflare AccountId under Settings → Advanced; it is stored in
`%AppData%\ContentManager\settings.json`. The API token is stored separately in
Windows Credential Manager and requires D1 Read and D1 Write permissions. The
legacy `CloudflareD1__AccountId` environment variable is still supported and is
migrated into local settings. On startup or connection test, the app looks for
the `content_manager` database and creates it if missing, then creates the
`system_settings` and `settings_state` tables when needed.

Application configuration, including general, appearance, logging, AI,
publishing, storage-provider, security, and website settings, is stored in
Cloudflare D1. The Cloudflare AccountId remains in local `settings.json`; the
Cloudflare API token and AI, publishing, storage, and website database
credentials remain in Windows Credential Manager. Website database host, port,
database name, username, and TLS preference are stored with the website profile
in D1; the password is excluded from settings backups.

Settings can be exported or imported as JSON or ZIP under Settings → Backup.
When D1 has not been connected, the export includes only the local Cloudflare
AccountId and marks the D1 section as unavailable. Importing that local-only
backup does not change D1 settings. API tokens, access keys, secret keys, and
passwords are never included in settings backups.

#### Authentication and security storage

First launch prompts the owner to create a master password; subsequent launches
require sign-in before the shell opens. Password verification uses
PBKDF2-SHA256, never plaintext storage. The security profile and up to 500 audit
entries are DPAPI-encrypted in
`%AppData%\ContentManager\Security\security.dat`. The sign-in screen is shown
on every startup; automatic ticket-based sign-in is disabled.
This is the project's selected local-persistence design and does not use D1
`SECURITY_PROFILE` or `SECURITY_AUDIT_LOG` tables.

The application can be locked manually or automatically after 5, 10, 15, or
30 minutes; `Never` disables automatic locking. Security options,
master-password changes, and the audit log are available under Settings →
Security. After five consecutive incorrect attempts, sign-in is rate-limited
starting at 30 seconds, increasing with further failures and capped at five
minutes.

#### Build

```powershell
dotnet build ContentManager.slnx
```

#### Test

```powershell
dotnet test tests\ContentManager.UnitTests\ContentManager.UnitTests.csproj
```

UnitTests includes Settings, authentication, and crawler checks. Tests are not
automatically executed as part of the build under the repository's guidance.

#### Run and debug

Open the repository in VS Code and press **F5**, then select
**Content Manager (WPF)**. The build task runs before the debugger starts.
Build and test tasks are also available from **Terminal → Run Task**.

### Development principles

- Keep business logic and data access out of the UI.
- Keep Domain independent from frameworks and infrastructure.
- Use repositories for database operations; do not access DbContext from the
  UI or Controllers.
- Prefer events and abstractions over direct module references.
- Use soft delete; do not hard-delete entities.
- Runtime-state features need a cache strategy, cleanup, logging, and tests.