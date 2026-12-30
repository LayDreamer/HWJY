# A04 历史增量还原

restore.cjs 专用于原始 A04 独立增量。它要求 Node.js 24、提交 d168d9216b1cf61c69e0d466ccef6f5eb0a6db71 的 1,493 份原始文件和匹配的外部 baseline.json。基线、目录、换行、哈希和 Host 上下文都必须一致。

只在确认匹配的隔离导出中使用。生成时从历史 Source 执行 `node tools/a04-delivery/restore.cjs Restore-01`。应用时在交付目录的上级目录执行 `node delivery/restore.cjs apply Restore-02` 和 `node delivery/restore.cjs verify Restore-02`。目标须为同级、未经构建的精确基线。中断后另取新目录，禁止覆盖已有成果。

多模块整合版本的 Host 与上述基线不同。请使用 tools/a01-install-v2/build.py 及本版审核通过的逐文件 SHA-256 清单生成整包。外部清单、运行目录和原始交付资料均留在本机。
