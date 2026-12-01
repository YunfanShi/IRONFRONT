# IRON FRONT 的 GitHub 推送地址

| 用途 | 地址 |
| --- | --- |
| GitHub 仓库 | [YunfanShi/IRONFRONT](https://github.com/YunfanShi/IRONFRONT) |
| Unity 游戏开发分支 | [codex/unity-port](https://github.com/YunfanShi/IRONFRONT/tree/codex/unity-port) |
| Git 远程 `origin`（SSH） | `git@github.com:YunfanShi/IRONFRONT.git` |

从工作区 `优化IRON FRONT` 进入子目录 `IRONFRONT`。这里是包含 `UnityProject` 和 `downloads` 的 Git 仓库。在这个目录运行以下命令，核对远端地址、当前分支和待提交的文件。

```sh
git remote get-url --push origin
git status --short --branch
```

Unity 版本在 `codex/unity-port` 上提交。macOS 试玩包使用 Git LFS，文件和同名版本的 `SHA256SUMS.txt` 放在 `downloads/macos/<版本号>/`，下载入口在仓库首页。

提交完成后，在 `codex/unity-port` 上运行以下命令。最后两条命令显示的提交哈希应一致。

```sh
git push origin codex/unity-port
git rev-parse HEAD
git ls-remote origin refs/heads/codex/unity-port
```
