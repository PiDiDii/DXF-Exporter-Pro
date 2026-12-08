# DXF Exporter Pro — Inventor 2027

Add-in C# / .NET 10 độc lập cho Autodesk Inventor 2027. Mã nguồn hiện tại là nguồn chuẩn của sản phẩm. Theo xác nhận của người dùng, add-in đã được nạp và chạy thử thành công trong Inventor 2027.

## Cấu trúc

```text
Core/       Xử lý tên file, DXF và các mô hình dữ liệu
Services/   Convert STEP, xuất DXF, BOM, PartInfo và preflight
UI/Forms/   Giao diện Convert, DXF, BOM, Settings, preview và progress
Commands/   Lệnh Ribbon theo ngữ cảnh Assembly/Part
Settings/   Cài đặt JSON và cấu hình BOM
Tests/      Kiểm tra cấu trúc DXF, cài đặt và BOM không cần Inventor
Examples/   Công cụ C# đổi Part Number/Browser Name và các rule iLogic cho Assembly
```

## Chức năng

- Ribbon Assembly được chia thành hai panel: “Tiền xử lý” (Convert STEP, Sửa Iproperty, Kiểm tra đồng tâm lỗ, Đổi hệ số K) và “Xử lý” (Xuất DXF, Xuất BOM, Xuất STEP). Ribbon Part chỉ giữ panel “Xử lý”.
- Đã bỏ lệnh Đổi Part Number/Browser Name riêng. “Sửa Iproperty” và “Kiểm tra đồng tâm lỗ” được tích hợp trực tiếp trong DLL C#, không chạy rule iLogic ngoài.
- “Đổi hệ số K” vẫn là rule iLogic được đóng gói riêng vì không thuộc hai chức năng C# đã tích hợp.
- Convert STEP sang Sheet Metal, xác định độ dày, tùy chọn gán A-Side vào mặt trong, tạo Flat Pattern; có lọc tên, hai chế độ Thickness, bỏ qua Flat Pattern sẵn có, tolerance, log và hủy tiến trình.
- Xuất DXF từ Flat Pattern cho part Sheet Metal hợp lệ; cửa sổ lọc liệt kê chi tiết theo bảng BOM, lọc kết hợp vật liệu + độ dày theo thời gian thực và cho phép chọn từng part. Khối thông tin gồm Độ dày, Số lượng, Vật liệu và Part Number được chèn thành một MTEXT; khi bật tùy chọn tâm, Part Number thuần được chèn trên layer `TEXT_MARK` bằng text style `Text_Mark_CNC`. Các MTEXT/TEXT được tạo có subclass marker DXF tương ứng; entity và symbol-table record được cấp handle, table owner/count và tên layer/style được chuẩn hóa, `$HANDSEED` được cập nhật trước khi ghi file. Có thể ghép thành file theo mẫu `<Tên Assembly/Part>_<Vật liệu>_<Độ dày>_Merged.dxf`, đồng thời mặc định vẫn tạo DXF lẻ; nếu file gộp chứa nhiều vật liệu hoặc độ dày khác nhau, phần tương ứng ghi `Mixed`. Tùy chọn xóa DXF lẻ sau khi ghép sẽ tránh tạo file lẻ và thư mục chứa chúng. Bố cục kết hợp sắp theo vật liệu A–Z, độ dày số học rồi số lượng tăng dần; mỗi hàng mới bắt đầu theo nhóm vật liệu + độ dày. Nhãn vật liệu/độ dày cách chi tiết đầu hàng 700 mm, cỡ chữ 35 và cách dòng 100 mm; Part Number thuần bên dưới part cách 300 mm. DXF được xuất theo phiên bản 2010 để hỗ trợ MTEXT và tăng khả năng tương thích với CAD ([DataIO Autodesk Inventor 2027](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/WriteFlatPatternAsDXF_Sample.htm)). Xung đột thuộc tính layer khi ghép được gộp thành một cảnh báo tóm tắt. Tùy chọn TEXT và thông tin DXF nằm ngay cửa sổ Xuất DXF; nút Cài đặt mở phần Layer/đường chấn. Màu ACI từng layer được giữ trong file gộp; khi trùng tên layer, định nghĩa gặp trước được giữ. Các cài đặt DXF nhớ lựa chọn gần nhất.
- Tùy chọn layer `IV_MARK_SURFACE` (mặc định tắt); khi tắt Tool Center, cả tên `IV_TOOL_CENTER` và biến thể `IV_Tool_center` đều được đưa vào danh sách ẩn.
- Lệnh Xuất DXF không cập nhật Description/Thickness và không lưu part nguồn; xuất BOM là lệnh riêng.
- Xuất BOM vào bản sao workbook `.xlsx` mẫu bằng ClosedXML, không cần Microsoft Excel; có xem trước danh sách Part Number/vật liệu/số lượng/kích thước trước khi xuất, tiến trình/hủy, định dạng kích thước `dài x rộng x độ dày` với dấu phẩy thập phân, và tùy chọn ghi Ngày (`dd/MM/yyyy`) cùng Tên dự án vào các ô tiêu đề đã cấu hình. Tên dự án lấy từ tên file tài liệu, không gồm phần mở rộng.
- Convert STEP có tùy chọn ghi log (mặc định bật) và hỏi có mở thư mục log sau khi ghi thành công; Ribbon được kiểm tra và khôi phục tab còn thiếu sau khi chạy lệnh.
- DXF được hậu xử lý và xác thực trước khi thay file đích. Báo cáo xuất ghi nhận kết quả và lỗi.

## Trạng thái kiểm thử

- Build add-in và UI Preview thành công, 0 cảnh báo/0 lỗi; bộ validation DXF/BOM đã chạy qua, gồm subclass marker MTEXT/TEXT, handle/owner/count/unique-name của bảng DXF, MTEXT bốn thông tin, text style `Text_Mark_CNC`, lọc kết hợp vật liệu/độ dày, nhãn đầu hàng 700/35/100 và ghi màu layer.
- Hai rule iLogic mới được đóng gói trong MSI; build C# không biên dịch nội dung rule. Chưa chạy các lệnh trong Inventor 2027.
- Người dùng xác nhận phiên bản trước đã được nạp và chạy thử thành công trong Inventor 2027. Nhóm thay đổi DXF/BOM/Convert STEP hiện tại vẫn cần kiểm tra thủ công trên Inventor 2027.
- MSI `1.0.14` của mã nguồn hiện tại đã được tạo thành công. WiX cấu hình không nâng cấp cùng phiên bản; ICE91 được suppress có chủ đích cho gói cài per-user. Hai rule iLogic cũ cho đồng tâm lỗ và iProperty đã được loại khỏi payload; chức năng tương ứng chạy trực tiếp trong DLL C#. Chưa thực hiện cài/nâng cấp/gỡ MSI trên máy thử sạch trong lần xác minh này.
- Cài đặt JSON đã qua kiểm tra tự động; cần xác nhận thêm việc đọc/ghi cấu hình khi nạp add-in trong Inventor sau thay đổi này.
- Việc chọn part theo Selection Set hiện hành và tự cập nhật metadata khi người dùng lưu part chưa được triển khai.

## Trạng thái phát hành

**Chưa nên phát hành MSI rộng rãi.** Cần xác nhận cài/nâng cấp/gỡ MSI trên máy thử sạch và kiểm tra Inventor 2027 sau thay đổi định dạng cài đặt JSON. Gói hiện không được ký số; cần quyết định và cấu hình ký nếu phân phối ngoài phạm vi nội bộ. Dùng [RELEASE_CHECKLIST.md](./RELEASE_CHECKLIST.md) để ghi nhận kết quả và quyết định phát hành.

## Cài đặt và lưu cấu hình

Cài đặt DXF và các lựa chọn gần nhất được lưu tại `%APPDATA%\Inventor_DXF_Exporter\ExportSettings.json`; cấu hình BOM riêng tại `%APPDATA%\Inventor_DXF_Exporter\BomExportSettings.json`.

File cấu hình INI dùng ở các bản trước không được tự import. Add-in không xóa file đó; các lựa chọn cần thiết có thể được thiết lập lại trong giao diện.

## Build và cài đặt MSI trên Windows

Cần Windows, Autodesk Inventor 2027 và .NET 10 SDK. Tại thư mục project chạy:

```powershell
.\build-installer.ps1
```

Nếu PowerShell chặn script chưa ký, chỉ trong cửa sổ PowerShell hiện tại chạy:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
.\build-installer.ps1
```

Nếu Inventor được cài ở đường dẫn khác:

```powershell
.\build-installer.ps1 -InventorBinPath "D:\Apps\Autodesk\Inventor 2027\Bin"
```

Script build add-in, gom dependency và tạo MSI per-user tại `dist\InventorDxfExporter-Setup.msi`. Trình cài đặt cho phép chọn thư mục chứa DLL, có Install/Repair/Remove và cài kèm hướng dẫn nhanh của PiDiDii; manifest vẫn được đặt vào thư mục Addins chuẩn để Inventor tự nạp add-in. Các file trung gian được tạo trong thư mục tạm và tự dọn sau khi build. Phiên bản được khai báo tại `InventorDxfExporter.csproj` (hiện tại `1.0.26`); tăng giá trị này cho mỗi changeset cần đóng gói. Script tự đọc version đó và truyền cùng giá trị vào DLL lẫn MSI. Version phải cao hơn bản đang cài để Windows Installer nâng cấp thay vì giữ hoặc cài song song. Có thể truyền `-ProductVersion` để override một lần; khi đó DLL và MSI đều dùng giá trị override. Nếu MSI đích đang bị khóa, script giữ nguyên file đó và tạo MSI mới với version cùng hậu tố riêng; dùng đường dẫn được in ở cuối log để cài. Script xác nhận rule iLogic đổi hệ số K vẫn được đưa vào payload; hai rule cũ được loại khỏi payload. Đóng hẳn Inventor trước khi cài, sau khi cài xong mở lại để add-in được nạp từ DLL mới. Cài MSI bằng cách mở file hoặc chạy:

```powershell
msiexec.exe /i .\dist\InventorDxfExporter-Setup.msi
```

Không cần cài add-in bằng cách chép thư mục hoặc nạp thủ công `.addin`; manifest được MSI cài cùng add-in. Đóng Inventor trước khi cài/cập nhật để tránh DLL đang dùng bị khóa. Có thể gỡ bằng **Installed apps** trong Windows hoặc lối tắt **Uninstall Inventor DXF Exporter Pro** trong Start Menu; lối tắt gọi Windows Installer để gỡ đúng phiên bản sản phẩm. Việc gỡ bỏ add-in không xóa cấu hình người dùng trong `%APPDATA%\Inventor_DXF_Exporter`.

Manifest dùng `<LoadAutomatically>1</LoadAutomatically>` và `<LoadBehavior>1</LoadBehavior>` để tự nạp add-in khi mở tài liệu. `LoadBehavior=10` nghĩa là chỉ nạp theo yêu cầu trong Add-In Manager/API.

## Kiểm tra tự động

Chạy kiểm tra DXF, TEXT, bend marks, lưu/đọc cài đặt JSON và BOM:

```powershell
dotnet run --project .\Tests\DxfProcessorValidation\DxfProcessorValidation.csproj
```

## Kiểm tra trong Inventor

Khi xác nhận thay đổi hoặc phát hành bản mới, chạy Convert, Xuất DXF và Xuất BOM trên một bản sao assembly thử nghiệm. Bao gồm part thiếu Flat Pattern, suppressed, part chưa lưu, thiếu material/thickness, reference lỗi và file trùng tên. Kiểm tra thêm Ribbon sau khi khởi động lại và sau khi reset giao diện.


## Điều chỉnh kích thước cửa sổ giao diện

Các kích thước ban đầu được đặt trong constructor của từng form bằng `ClientSize` (vùng bên trong cửa sổ). `MinimumSize` giới hạn kích thước thu nhỏ; `FormBorderStyle` quyết định người dùng có kéo đổi kích thước được hay không. Ví dụ: [BomForm.cs](./UI/Forms/BomForm.cs), [ExportSettingsForm.cs](./UI/Forms/ExportSettingsForm.cs) và [DxfExportForm.cs](./UI/Forms/DxfExportForm.cs) dùng `FormBorderStyle.Sizable`.

Khi chỉnh layout:

- Đổi kích thước mở đầu tại `ClientSize`; nếu cho phép thu nhỏ, điều chỉnh `MinimumSize` tương ứng. Cửa sổ Xuất DXF hiện có thể resize.
- Sửa các hàng/cột trong `TableLayoutPanel.RowStyles` và `ColumnStyles` khi một vùng cần thêm chỗ. Các vùng chính thường dùng `Dock = Fill`; tránh đặt tọa độ tuyệt đối cho control co giãn.
- Với cửa sổ phải thay đổi theo người dùng, đặt `FormBorderStyle.Sizable`, `MinimumSize` hợp lý và dùng `Dock`/`Anchor` cùng hàng `SizeType.Percent` để nội dung co giãn.
- Chạy `.\Preview-Settings.ps1` để kiểm tra trực quan các form mẫu; sau đó build add-in để kiểm tra cửa sổ chạy trong Inventor. Kích thước WinForms chịu ảnh hưởng DPI, nên cần thử ở độ phân giải/tỷ lệ màn hình thực tế.

## Xem trước giao diện

Chạy `.\Preview-Settings.ps1` để xem form mà không cần mở Inventor. Dữ liệu là mẫu; nút xác nhận không gọi service xuất/Convert và không tạo file. Sau khi sửa code, đóng cửa sổ rồi chạy lại để build và xem phiên bản mới.

## Xuất BOM

Chọn file `.xlsx` mẫu, thư mục lưu và ánh xạ cột/dòng. Mặc định ghi worksheet đầu tiên từ dòng 11: STT (A), Tên chi tiết (C), Hình ảnh (D), Kích thước (E), Vật liệu (K), Số lượng (M). Có thể nhập riêng địa chỉ ô tiêu đề để ghi Tên dự án và Ngày; để trống nếu không dùng. Mỗi lần xuất tạo file BOM mới; file mẫu, worksheet khác và các ô không ánh xạ được giữ nguyên. Tiến trình được cập nhật khi thu thập chi tiết, chuẩn bị từng hàng và ghi workbook; thao tác lưu workbook của ClosedXML là đồng bộ.
