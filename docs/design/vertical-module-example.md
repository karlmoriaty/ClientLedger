# 垂直模块示例设计：笔记模块

## 1. 背景与目标

ClientLedger 的平台底座声称支持业务模块扩展，但仓库中只有 CRM 一个模块，缺少一个可独立加载的垂直示例。1.0.7 增加 `ClientLedger.Modules.Notes`，用于验证模块契约、独立数据表、权限、导航和页面装配。

## 2. 模块边界

- 程序集：`ClientLedger.Modules.Notes`
- 模块 Id：`notes`
- 显示名：笔记
- 版本：`1.0.0`
- 最低宿主版本：`1.0.0`
- 数据表前缀：`notes_`
- 不引用 CRM 模块实现；只依赖 Foundation / Data / Security / Shell 公共契约。

## 3. 数据模型

表 `notes_note`：

| 字段 | 类型 | 说明 |
|---|---|---|
| id | TEXT PK | `note_` 前缀 |
| title | TEXT | 标题，必填 |
| body | TEXT | 正文 |
| owner | TEXT | Windows 账户 |
| created_utc | TEXT | 创建时间 |
| updated_utc | TEXT | 更新时间 |
| is_deleted | INTEGER | 软删除 |

迁移：`NotesMigrationSource`，模块 Id `notes`，版本 1。

权限：

- `notes.note.read`：查看笔记；只读及以上角色。
- `notes.note.write`：新建、编辑、删除笔记；业务员及以上角色。

## 4. 宿主接入

实现 `IModule`：

- `Manifest`：声明 `notes` 身份、版本、最低宿主版本和权限。
- `ConfigureServices`：注册 `IMigrationSource`、`NoteStore`、`NotesViewModel`。
- `RegisterNavigation`：注册左侧导航「笔记」，图标复用 `Icon.FileText`，Order `90`，权限 `notes.note.read`。
- `ResourceDictionaryUris`：提供 `ModuleTemplates.xaml`，把 `NotesViewModel` 映射到 `NotesView`。

`AppBootstrap` 模块列表加入 `new NotesModule()`；App 项目增加项目引用。

## 5. 页面

- 左侧：搜索框、新建按钮、笔记列表（标题、更新时间）。
- 右侧：详情/编辑两种状态。
- 支持新建、编辑、删除、搜索、保存；无写权限时按钮不可用。
- 选中自动带出标题和正文。
- 使用现有 Shell 样式与主题令牌，自动适配 Paper / Ink。

## 6. 数据与审计

- 列表与详情遵循 `DataScope`：业务员只看到自己负责的笔记。
- 保存、删除走 `IUnitOfWork` 事务。
- 审计动作：`notes.note.create`、`notes.note.update`、`notes.note.delete`。
- 软删除，不做物理删除。

## 7. 错误处理

- 标题为空：提示且不写入。
- 无权限：服务层拒绝，UI 提示。
- 读取/写入异常：记录日志，页面显示错误摘要，不崩溃。

## 8. 测试

- `notes_note` 迁移可执行。
- `NoteStore` 保存、列表、删除闭环。
- `IModule` 清单、导航与权限声明可加载。
- App 启停后导航出现「笔记」，数据写入与读取正常。
- 现有 43 个测试继续通过。

## 9. 默认决策

1. **模块类型**：独立程序集、独立表、独立权限。
2. **业务模型**：标题 + 正文 + 所有者，不做富文本/附件。
3. **权限**：只读可查看，业务员可写，主管/所有者继承。
4. **数据范围**：业务员只看自己的笔记，主管/所有者看全部。
5. **模板**：复用 Shell 现有控件与主题，不引入新 UI 依赖。