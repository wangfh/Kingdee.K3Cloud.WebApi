# Kingdee.K3Cloud.WebApi

金蝶云星空（K/3 Cloud）WebAPI 客户端类库，基于 C#/.NET 实现，同时支持 .NET Framework 与 .NET Core，所有功能均提供**同步 / 异步双 API**。

> **免责声明**：本项目为社区开发的非官方开源项目，与金蝶软件（Kingdee）官方无任何关联。"Kingdee"、"金蝶"、"金蝶云星空"、"K/3 Cloud" 等名称及商标归金蝶软件有限公司所有，本项目仅用于对其公开 WebAPI 的第三方封装，仅限学习与合法授权用途使用。

## 项目简介

本类库封装了金蝶云星空 WebAPI 的 HTTP 通信细节（登录会话管理、请求拼接、响应解析），让 .NET 应用可以像调用本地方法一样操作金蝶云星空的单据、基础资料、库存与预算等业务对象。

核心特性：

- **多目标框架**：`net45` / `net461` / `netstandard2.0` 一套代码同时支持 .NET Framework 与 .NET Core/.NET 5+。
- **同步 / 异步双 API**：每个功能均提供 `Xxx` / `XxxAsync` 两个版本，异步方法内部统一使用 `ConfigureAwait(false)`。
- **会话自动管理**：基于 `CookieContainer` 自动维护登录会话，支持自动登录（`AutoLogin`）与会话失效自动重登重试（`RetryOnSessionExpired`）。
- **多种登录方式**：账号密码、AppSecret（第三方应用授权）、集成秘钥文件（SimplePassport），并支持登录时指定组织。
- **强类型结果**：写操作统一返回 `K3OperationResult`，可直接判断 `IsSuccess`、读取错误明细与成功实体；HTTP 层错误通过 `K3ApiException` 抛出（含状态码与响应正文）。

## 项目结构

```
myk3api/
├── Kingdee.K3Cloud.WebApi.slnx              # 解决方案（新版 XML 格式）
├── src/Kingdee.K3Cloud.WebApi/              # 类库源码
│   ├── K3CloudClient.cs                      # 核心客户端：HTTP 通信、登录/注销、通用调用 Execute
│   ├── K3CloudClient.Form.cs                # 动态表单操作：保存/批量保存/删除/提交/审核/下推/分配等
│   ├── K3CloudClient.Query.cs               # 查询与组织上下文：单据查询/元数据查询/切换组织/库存/预算
│   ├── K3CloudClient.Misc.cs                # 工作流审批、发送站内消息
│   ├── K3CloudOptions.cs                     # 客户端配置项
│   ├── K3Services.cs                         # WebAPI 服务方法名常量表
│   └── Models/
│       ├── BillQueryRequest.cs              # 单据查询请求参数
│       └── K3ApiModels.cs                   # 响应模型（K3OperationResult/K3ApiException 等）
├── tests/Kingdee.K3Cloud.WebApi.Tests/      # xUnit 测试项目（net8.0）
│   ├── K3MockServer.cs                      # 本地模拟金蝶服务器（TcpListener 实现，无需真实环境）
│   └── K3CloudClientTest.cs 等              # 单元测试（基于模拟服务器断言请求/响应/会话）
└── 星空WebAPI.postman_collection.json       # Postman 接口集合（手工调试用）
```

## 环境要求

- 类库：.NET Framework 4.5+ / .NET Standard 2.0 及以上（.NET Core 2.0+、.NET 5/6/8 均可引用）
- 依赖：`Newtonsoft.Json 13.0.3`
- 测试项目：.NET 8.0 SDK、xUnit 2.7.0
- 编译未安装 .NET Framework Targeting Pack 的机器：已通过 `Microsoft.NETFramework.ReferenceAssemblies` 引用程序集包解决，无需额外安装

## 快速开始

### 1. 引用类库

在项目文件中添加项目引用，或编译后直接引用 `Kingdee.K3Cloud.WebApi.dll`。

### 2. 构造客户端并登录

```csharp
using Kingdee.K3Cloud.WebApi;

var options = new K3CloudOptions
{
    ServerUrl = "http://localhost/k3cloud",   // 星空站点地址
    AcctID    = "5e53350aa5f7ab",             // 账套 ID
    UserName  = "demo",
    Password  = "888888"
};

using (var client = new K3CloudClient(options))
{
    // 默认 AutoLogin = true，首次调用业务接口时自动登录；
    // 也可显式调用 client.Login();
}
```

登录方式按配置自动选择，优先级：**集成秘钥文件（SimplePassport）> AppSecret > 账号密码**。也可显式调用 `LoginByPassword` / `LoginByAppSecret` / `LoginBySimplePassport` / `LoginByOrgNumber`（指定组织）。

### 3. 保存单据

```csharp
var result = client.Save("ORG_Organizations",
    "{\"Model\":{\"FNumber\":\"10009\",\"FName\":\"上海分公司\"}}");
if (!result.IsSuccess)
    throw new Exception(result.Message);
```

### 4. 单据查询

```csharp
// 便捷重载：表单 ID、返回字段、过滤条件、排序、分页
var rows = client.ExecuteBillQuery(
    "PUR_PurchaseOrder",
    "FBillNo,FSupplierId.FNumber",
    "FBillNo like 'CGDD%'", "FBillNo ASC", 0, 100);

foreach (var row in rows)
    Console.WriteLine(string.Join(" | ", row));   // 元素顺序与 FieldKeys 一致
```

### 5. 通用调用与自定义接口

```csharp
// 任意标准服务
string raw = client.Execute(
    "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Save",
    formId, jsonData);

// 金蝶二开自定义接口（服务名含程序集名）
string raw2 = client.ExecuteCustomService(
    "WebAPIServiceTest.CustomBusinessService.ExecuteService,WebAPIServiceTest", param1);
```

## API 概览

| 分类 | 方法（同步版，均有对应 Async 版） | 对应金蝶接口 |
|------|------|------|
| 登录 | `Login` / `LoginByPassword` / `LoginByAppSecret` / `LoginBySimplePassport` / `Logout` | AuthService 系列 |
| 表单写操作 | `Save` / `BatchSave` / `Delete` / `Submit` / `Audit` / `UnAudit` / `CancelAssign` | DynamicFormService 系列 |
| 下推/分配 | `Push` / `Allocate` | Push / Allocate |
| 通用操作 | `ExcuteOperation` / `Forbid` / `Enable` / `Cancel` | ExcuteOperation |
| 分组维护 | `GroupSave` / `GroupDelete` | GroupSave / GroupDelete |
| 查询 | `ExecuteBillQuery` / `View` / `QueryBusinessInfo` | ExecuteBillQuery / View / QueryBusinessInfo |
| 组织上下文 | `SwitchOrg` | SwitchOrg |
| 库存/预算 | `GetInventoryData` / `GetBudgetBalance` | SCM 库存查询 / 预算余额查询 |
| 工作流/消息 | `WorkflowAudit` / `SendMsg` | WorkflowAudit / SendMsg |
| 通用调用 | `Execute` / `Execute<T>` / `ExecuteCustomService` | 任意 kdsvc 服务 |

## 配置项说明（K3CloudOptions）

| 属性 | 说明 | 默认值 |
|------|------|--------|
| `ServerUrl` | 星空服务地址（必填） | — |
| `AcctID` | 账套 ID | — |
| `UserName` / `Password` | 账号密码登录凭据 | — |
| `AppId` / `AppSecret` | 第三方应用授权（优先于账号密码） | — |
| `SimplePassport` | 集成秘钥文件内容（优先级最高） | — |
| `Lcid` | 语言标识（2052 简体中文 / 1033 英文） | 2052 |
| `TimeoutSeconds` | 请求超时（秒） | 120 |
| `AutoLogin` | 调用业务接口前自动登录 | true |
| `RetryOnSessionExpired` | 会话失效（401/登录页响应）时自动重登并重试一次 | true |

## 构建与测试

```bash
# 构建类库（多目标框架）
dotnet build src/Kingdee.K3Cloud.WebApi

# 运行单元测试（基于本地模拟服务器，无需真实金蝶环境）
dotnet test tests/Kingdee.K3Cloud.WebApi.Tests
```

测试架构说明：

- **单元测试**：`K3MockServer` 基于 `TcpListener` 在 127.0.0.1 随机端口实现了一个纯托管的金蝶 WebAPI 模拟服务器，可注册持久/一次性响应、捕获请求 URL、请求体与 Cookie，用于断言登录链路、会话重试、参数拼接等行为，不依赖真实环境，可直接在 CI 中运行。
- **真实环境测试**：如需连接真实星空站点做联调，请自行编写 E2E 测试，连接信息（地址、账套、凭据）一律通过环境变量或加密配置注入，**严禁硬编码到代码或提交到版本库**。

## 注意事项

1. **敏感信息**：连接真实环境的地址、账套与凭据请通过环境变量或加密配置提供，严禁硬编码到代码、测试或配置文件中，更不要提交到版本库。
2. **会话与并发**：登录链路内部使用信号量 + 双检锁保证并发安全；`K3CloudClient` 实例非线程安全地共享业务调用，多线程场景建议每线程独立实例或自行加锁。
3. **.NET Framework 4.5 + HTTPS**：构造函数已自动尝试启用 TLS 1.2（`ServicePointManager.SecurityProtocol |= Tls12`），无需调用方额外设置。
4. **金蝶特殊响应**：账套不存在等场景金蝶会返回 `response_error:...` 纯文本，客户端会提取其中"错误信息/错误编号"行作为异常消息，避免丢失根因。
## 许可证

本项目基于 [MIT License](LICENSE) 开源。

## 相关链接

- 金蝶云星空 WebAPI 官方文档：请在金蝶云社区（dev.kingdee.com）检索"WebAPI 开发指南"。