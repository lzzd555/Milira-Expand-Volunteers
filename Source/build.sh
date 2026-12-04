#!/bin/bash
# MiliraVolunteers 构建脚本：一键编译，失败即停
set -euo pipefail
cd "$(dirname "$0")"
dotnet build MiliraVolunteers.csproj -c Release
echo "==> 构建完成：$(cd ../1.7/Assemblies && ls MiliraVolunteers.dll 2>/dev/null || echo '未找到输出 DLL！')"
