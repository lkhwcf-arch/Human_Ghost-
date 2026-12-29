# Claude Code 작업 안내

이 프로젝트의 작업 규칙은 `AGENTS.md` 한곳에서 관리합니다. Claude Code도 아래 규칙을 그대로 따릅니다.

@AGENTS.md

```mermaid
flowchart LR
    A["AGENTS.md 규칙"] --> B["README·인수인계 문서 읽기"]
    B --> C["작업. 필요하면 Unity MCP"]
    C --> D["Verify-Project 검사"]
```

## Claude Code 추가 사항

- 작업 시작 시 README와 `Docs/개발자용 설계문서/다른 PC 작업 시작과 설계원칙 인수인계.md`를 먼저 읽습니다.
- Unity 에디터 조작이 필요하면 MCP for Unity(`com.coplaydev.unity-mcp`) 도구를 사용합니다. 에디터가 열려 있고 MCP 연결이 켜져 있어야 합니다.
- 검증은 `./Tools/Verify-Project.ps1 -CompileUnity`를 사용합니다.
