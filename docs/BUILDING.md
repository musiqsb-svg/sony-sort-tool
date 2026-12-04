# 빌드·테스트

SONY 타입 정리기를 소스 코드로 빌드하고 시험하는 방법입니다.
프로그램을 쓰기만 한다면 이 문서는 필요 없습니다. [README](../README.md)를 보세요.

## 준비

빌드에는 Windows 10/11에 들어 있는 C# 컴파일러(.NET Framework 4.x)만 씁니다. 따로 설치할 것은 없습니다.

## 빌드와 테스트

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Test
```

| 결과 파일 | 내용 |
|---|---|
| `dist\SonySortTool.exe` | 프로그램. 설치하지 않아도 실행됩니다. |
| `dist\Setup.exe` | 설치 파일. 배포 이름은 `SONY 타입 정리기 설치.exe` |
| `dist\Uninstall.exe` | 제거 파일. 배포 이름은 `SONY 타입 정리기 제거.exe` |
| `build\OrganizerTest.exe` | 정리 로직 테스트 |
| `build\UpdaterTest.exe` | 새 버전 확인·내려받기 테스트 |
| `tests\SetupTest.ps1` | 설치·제거 테스트 |

**정리 로직 테스트**

- `OrganizerTest.exe`는 실제 카드(ILCE-7M5) 구조를 본뜬 가짜 카드로 여러 상황을 시험합니다.
- `OrganizerTest.exe --replica <폴더>`는 실제 카드 폴더의 복제본으로 시험합니다. 복제본에서 XML은 내용까지 복사하고, 다른 파일은 1바이트로 만듭니다. 원본 폴더는 바뀌지 않습니다.

**새 버전 확인 테스트**

- `UpdaterTest.exe`는 인터넷 없이 시험합니다. 항목: 릴리스 주소에서 버전 읽기, 버전 비교, 파일 지문 확인, zip에서 설치 파일 꺼내기
- `UpdaterTest.exe --online`은 GitHub의 실제 릴리스로 시험합니다. 가장 새 릴리스를 내려받고 파일 지문을 확인합니다. 설치 파일은 실행하지 않습니다.

**설치·제거 테스트**

- 테스트는 임시 폴더와 별도 레지스트리 키(`/sandbox`)만 씁니다. 그래서 PC에 설치된 프로그램은 바뀌지 않습니다.
- 테스트 항목: 새로 설치, 다시 설치, 이전 버전 업데이트, 실행 중 설치 막기, 제거, 업데이트 방식(`/update`)

## 배포 파일 만들기

1. 버전을 두 곳에 쓰세요: `src\Product.cs`의 `Version`, `src\app.manifest`
2. 아래 명령을 실행하세요. 테스트를 통과해야 배포 파일이 생깁니다.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Release
```

```
release\
├ SonySortTool-<버전>.zip    ← GitHub 릴리스에 올리는 파일
│   ├ SONY 타입 정리기 설치.exe
│   ├ SONY 타입 정리기 제거.exe
│   └ 사용 안내.txt
└ SHA256.txt                ← GitHub 릴리스에 올리는 파일. 파일 지문은 릴리스 노트에도 붙임
```

3. GitHub 릴리스를 만드세요. 태그 이름은 `v<버전>`입니다. zip과 `SHA256.txt`를 릴리스에 올리세요.

프로그램의 업데이트 기능이 이 두 파일을 받습니다. 태그 이름이나 파일 이름이 다르면 업데이트가 되지 않습니다.

## 새 버전 확인과 업데이트

| 단계 | 내용 |
|---|---|
| 확인 | 프로그램이 `releases/latest` 주소가 넘겨 주는 주소에서 버전 번호만 읽습니다. 설치한 프로그램만 열 때 확인합니다. |
| 내려받기 | 사용자가 [업데이트]를 누르면 릴리스의 zip과 `SHA256.txt`를 받습니다. 파일 지문이 다르면 멈춥니다. |
| 설치 | 프로그램이 zip 안의 설치 파일을 `/update`로 실행합니다. 설치 파일이 프로그램을 닫고, 바꾸고, 다시 엽니다. |

- 설치하지 않고 실행한 `dist\SonySortTool.exe`는 열 때 확인하지 않습니다. [업데이트]를 누르면 내려받기 페이지를 엽니다.
- 설치 옵션(바탕화면 아이콘, 우클릭 메뉴)은 업데이트 전 상태 그대로 둡니다.

## 소스 구조

| 경로 | 내용 |
|---|---|
| `src\Organizer.cs` | 소니 카드 정리 로직 (미리보기·정리·되돌리기) |
| `src\MainForm.cs` | 화면 |
| `src\Ui.cs` | 화면 공통 부품 (버튼·토글·진행 막대·카드·머리 그림). 설치·제거 파일도 씁니다. |
| `src\Product.cs` | 이름·버전·색 등 제품 정보 |
| `src\FolderPicker.cs` | 폴더 선택 창 |
| `src\Settings.cs` | 설정 저장 |
| `src\Updater.cs` | 새 버전 확인·내려받기 |
| `setup\Setup.cs` | 설치·제거 파일. 같은 소스로 두 파일을 만듭니다. |
| `setup\guide.txt` | 배포 zip의 `사용 안내.txt` |
| `assets\make_icon.ps1` | 아이콘 (프로그램 · 설치 · 제거) |
| `assets\art\` | 설치 화면과 프로그램 화면의 그림 |
| `assets\readme\` | README 그림 |
