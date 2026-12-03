# Changelog

## v1.0.3 (2026-12-03)

### Added
- 报价单打印：报价详情页可将选中报价按 A4 版式发送到系统打印机。
- 报价单 PDF：通过 Windows `Microsoft Print to PDF` 输出 PDF，包含客户信息、明细、折扣、税额、合计、备注和确认签名区。
- 报价单版式说明文档 `docs/design/quote-pdf-print.md`。

## v1.0.2 (2026-12-02)

### Added
- 客户 CSV 导入/导出：支持中文表头与英文别名、UTF-8 BOM、按客户 ID 更新、公式注入防护。
- 数据库备份校验与从备份还原：校验 SQLite 完整性、自动生成 `pre-restore` 安全备份、重启后生效。
- 新增 `platform.data.restore` 权限，仅所有者可执行还原。
- 新增 CSV 与备份还原设计文档 `docs/design/csv-import-export-and-backup-restore.md`。
- 新增 Windows CI 工作流。

### Changed
- 客户导入在一个 SQLite 事务内完成，任一行失败则整批回滚。
- 数据页保留「立即备份」，新增「从备份还原…」。

## v1.0.1 (2026-11-22)

### Added
- 接入 Velopack 自动更新：启动后静默检查更新，设置页可手动检查、下载、重启安装。
- 新增安装版（Setup），支持增量更新与静默安装；便携版继续提供。

## v1.0.0 (2026-11-22)

### Added
- 首个公开版本：本地优先 CRM，客户、联系人、跟进、日程、报价与基础报表。