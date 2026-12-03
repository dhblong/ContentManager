# Content Manager

> **Tiếng Việt** | [English](#english)

Content Manager là ứng dụng desktop quản lý nội dung website, hướng tới quản
lý bài viết và media, SEO, quy trình xuất bản, nhiều website và hỗ trợ sáng tạo
nội dung bằng AI.

Repository hiện chứa bộ khung solution, cửa sổ WPF khởi đầu và cấu hình build,
test, debug cho VS Code. Các module nghiệp vụ, tích hợp Cloudflare D1 và các
provider bên ngoài vẫn đang trong kế hoạch triển khai.

## Công nghệ

- .NET 11 và WPF
- MVVM với CommunityToolkit.Mvvm
- Clean Architecture và Module Monolith
- EF Core; Cloudflare D1 là nền tảng dữ liệu mục tiêu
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
| `ContentManager.Infrastructure` | Tích hợp persistence, repository và dịch vụ bên ngoài. |
| `ContentManager.UI` | Thư viện WPF cho style, control và thành phần giao diện dùng lại. |
| `ContentManager.Presentation` | WPF desktop host, shell, view và ViewModel. |
| `ContentManager.UnitTests` | Project xUnit cho kiểm thử đơn vị. |

Các project hiện chủ yếu là scaffold. UI có shell ban đầu; nghiệp vụ, tích hợp
cơ sở dữ liệu và test có ý nghĩa cần được bổ sung theo từng feature.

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

### Build

```powershell
dotnet build ContentManager.slnx
```

### Test

```powershell
dotnet test tests\ContentManager.UnitTests\ContentManager.UnitTests.csproj
```

Project UnitTests hiện mới có test mẫu từ template; hãy bổ sung kiểm thử hành
vi cho Domain, Application và Controllers khi triển khai logic.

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

This repository currently contains the solution scaffold, an initial WPF
window, and VS Code build, test, and debug configuration. Business modules,
Cloudflare D1 integration, and external providers remain planned work.

### Technology

- .NET 11 and WPF
- MVVM with CommunityToolkit.Mvvm
- Clean Architecture and a modular monolith
- EF Core; Cloudflare D1 is the target data platform
- Microsoft.Extensions.Hosting and dependency injection
- Serilog
- xUnit

### Current projects

| Project | Responsibility |
| --- | --- |
| `ContentManager.Domain` | Domain model and rules; independent of other layers. |
| `ContentManager.Application` | Use cases, workflows, and application contracts. |
| `ContentManager.Controllers` | Facade coordinating the UI and Application layer. |
| `ContentManager.Infrastructure` | Persistence, repositories, and external integrations. |
| `ContentManager.UI` | Reusable WPF styles, controls, and UI components. |
| `ContentManager.Presentation` | WPF desktop host, shell, views, and ViewModels. |
| `ContentManager.UnitTests` | xUnit unit test project. |

`ContentManager.Presentation` currently fills the desktop-host role described
in `AGENTS.md` as `ContentManager.Desktop`.

Most projects are scaffolds. The initial UI shell exists; business logic,
database integration, and meaningful tests should be added with each feature.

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

#### Build

```powershell
dotnet build ContentManager.slnx
```

#### Test

```powershell
dotnet test tests\ContentManager.UnitTests\ContentManager.UnitTests.csproj
```

The UnitTests project currently contains only the template test. Add behavioral
tests for Domain, Application, and Controllers as implementation proceeds.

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