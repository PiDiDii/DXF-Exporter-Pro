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

- Ribbon Assembly có bốn nhóm “Tiền xử lý”, “Kiểm tra lỗ”, “Xử lý” và “Thông tin”. Ribbon Part có “Xử lý” và “Thông tin”. Cả hai hiển thị phiên bản DLL trong nhóm “Thông tin”.
- “Sửa Iproperty” và “Kiểm tra lỗ và bu lông” chạy trực tiếp trong DLL C#. Đã bỏ lệnh Đổi Part Number/Browser Name riêng.
- “Đổi hệ số K” vẫn là rule iLogic được đóng gói riêng vì không thuộc hai chức năng C# đã tích hợp.
- Convert STEP sang Sheet Metal, xác định độ dày, tùy chọn gán A-Side vào mặt trong, tạo Flat Pattern; có lọc tên, hai chế độ Thickness, bỏ qua Flat Pattern sẵn có, tolerance, log và hủy tiến trình.
- Xuất DXF từ Flat Pattern cho part Sheet Metal hợp lệ; cửa sổ lọc liệt kê chi tiết theo bảng BOM, lọc kết hợp vật liệu + độ dày theo thời gian thực và cho phép chọn từng part. Khối MTEXT `DXF_INFO` rộng 250 mm, cách dòng cố định 25 mm. **Vị trí chèn text thông tin** có ba lựa chọn. **Phía dưới** ghi độ dày, số lượng, vật liệu và Part Number. **Tâm chi tiết** chỉ ghi số lượng và Part Number. **Không hiện** ẩn khối thông tin của từng chi tiết. Ô **Chèn Part Number màu đỏ vào tâm chi tiết** điều khiển riêng nhãn `TEXT_MARK` trên cả DXF lẻ và DXF gộp. Khi cùng bật hai nhãn ở tâm, mã đỏ nằm dưới khối thông tin và cả nhóm được căn giữa. Các MTEXT/TEXT được tạo có subclass marker DXF tương ứng; entity và symbol-table record được cấp handle, table owner/count và tên layer/style được chuẩn hóa, `$HANDSEED` được cập nhật trước khi ghi file. Có thể ghép thành file theo mẫu `<Tên Assembly/Part>_<Vật liệu>_<Độ dày>_Merged.dxf`, đồng thời mặc định vẫn tạo DXF lẻ; nếu file gộp chứa nhiều vật liệu hoặc độ dày khác nhau, phần tương ứng ghi `Mixed`. Tùy chọn xóa DXF lẻ sau khi ghép sẽ tránh tạo file lẻ và thư mục chứa chúng. Bố cục kết hợp sắp theo vật liệu A–Z, độ dày số học rồi số lượng tăng dần; mỗi hàng mới bắt đầu theo nhóm vật liệu + độ dày. Nhãn vật liệu/độ dày cách chi tiết đầu hàng 700 mm, cỡ chữ 35 và cách dòng 100 mm. Nhãn đầu hàng vẫn xuất hiện khi chọn **Không hiện** nếu layer `DXF_INFO` đang bật. DXF được xuất theo phiên bản 2010 để hỗ trợ MTEXT và tăng khả năng tương thích với CAD ([DataIO Autodesk Inventor 2027](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/WriteFlatPatternAsDXF_Sample.htm)). Xung đột thuộc tính layer khi ghép được gộp thành một cảnh báo tóm tắt. Tùy chọn TEXT và thông tin DXF nằm ngay cửa sổ Xuất DXF; nút Cài đặt mở phần Layer/đường chấn. Màu ACI từng layer được giữ trong file gộp; khi trùng tên layer, định nghĩa gặp trước được giữ. Các cài đặt DXF nhớ lựa chọn gần nhất.
- Tùy chọn layer `IV_MARK_SURFACE` (mặc định tắt); khi tắt Tool Center, cả tên `IV_TOOL_CENTER` và biến thể `IV_Tool_center` đều được đưa vào danh sách ẩn.
- Lệnh Xuất DXF không cập nhật Description/Thickness và không lưu part nguồn; xuất BOM là lệnh riêng.
- [Xuất BOM](#xuất-bom) vào bản sao tệp Excel mẫu bằng ClosedXML. Có thể gán nhiều công đoạn cho từng chi tiết của Assembly tổng, lọc theo vật liệu, độ dày và công đoạn rồi xuất một hoặc nhiều tệp.
- Convert STEP có tùy chọn ghi log (mặc định bật) và hỏi có mở thư mục log sau khi ghi thành công; Ribbon được kiểm tra và khôi phục tab còn thiếu sau khi chạy lệnh.
- DXF được hậu xử lý và xác thực trước khi thay file đích. Báo cáo xuất ghi nhận kết quả và lỗi.

## Sửa iProperty và chọn chi tiết xuất DXF

Trong **Sửa iProperty**, tiêu đề bảng, danh sách **Cột hiển thị** và ô **Cột** của **Tìm & thay thế** dùng cùng tên tiếng Anh. Mở **Cột hiển thị** để chọn thuộc tính đã có trong cụm lắp ráp hoặc các tài liệu con. Thuộc tính do người dùng định nghĩa có hậu tố `(Custom)` để phân biệt với thuộc tính chuẩn cùng tên. Hai cột **Material** và **Thickness (mm)** chỉ dùng để xem.

Khi **Xem trước**, Part Number gồm tiền tố, chữ cái theo loại tài liệu và số thứ tự chung theo thứ tự các dòng được tạo mã. Cụm lắp ráp ở mọi bậc dùng `A`, chi tiết thường dùng `P`, tấm kim loại dùng `T`. Dòng có nhãn **(Thư viện)** dùng `L` khi bật **Cho phép sửa/đổi tên file thư viện**. Chọn **Ghi mới hoàn toàn** nếu muốn thay mã đã có. Kiểm tra kết quả và đánh dấu các dòng cần ghi trước khi **Áp dụng thay đổi**.

Để tạo thuộc tính, bấm **Thêm cột tùy chỉnh**, nhập tên, điền giá trị vào bảng rồi chọn các hàng cần ghi. Bấm **Áp dụng thay đổi** để ghi vào tài liệu Inventor. Ô trống không tạo thuộc tính mới. Giá trị mới được tạo dưới dạng văn bản để giữ các số 0 đầu mã. Khi sửa thuộc tính đã có, chương trình giữ kiểu dữ liệu của từng tài liệu. Đánh dấu **Lưu file sau khi áp dụng** nếu cần lưu xuống đĩa.

Khi xuất DXF, bảng lọc ban đầu chỉ đọc thông tin cần để chọn chi tiết và đếm số lượng. Sau khi bấm **Xuất DXF chi tiết đã chọn**, chương trình đọc kích thước Flat Pattern một lần cho mỗi chi tiết đang hiển thị và được tích. Bước kiểm tra và bước xuất dùng chung danh sách này.

## Kiểm tra lỗ và bu lông

Trong Assembly, mở **DXF Exporter → Kiểm tra lỗ → Kiểm tra lỗ và bu lông**.

1. Chọn phạm vi kiểm tra. Ba ngưỡng có thể chỉnh được. Mặc định, độ lệch ngang đến 0,05 mm là đạt, trên 0,05 đến 3 mm là lệch. Hai lỗ lệch ngang trên 3 mm hoặc cách nhau trên 30 mm dọc trục sẽ không được ghép.
2. Nếu chỉ cần một cặp kích thước, bật **Chỉ cặp lỗ theo đường kính** và nhập ØA, ØB theo mm. Hai đường kính có thể đổi chỗ cho nhau, mỗi giá trị cho phép sai lệch ±0,01 mm.
3. Bấm **Chạy kiểm tra**. Mỗi cặp chỉ xuất hiện một lần. Ba tấm chung trục có hai cặp liền kề nhưng chỉ tính một vị trí bu lông. Khi lọc theo đường kính, cả hai cặp phải thỏa bộ lọc để tính chung ba tấm.
4. Xem **Tổng hợp**, **Chi tiết lỗ**, **Cảnh báo** hoặc **Xuất CSV**. Chọn một dòng và bấm **Tìm lỗ trên mô hình** để làm nổi bật riêng vị trí đó. Bấm **Hiện màu** khi cần tô toàn bộ kết quả.

**Tạo / mở Design View** dùng khung nhìn riêng `KiemTraLo` trong Assembly. Lưu tệp `.iam` để giữ khung nhìn. Màu kiểm tra chỉ hiển thị tạm thời và có thể xóa bằng **Xóa màu kiểm tra** trên Ribbon ngay cả khi đã đóng báo cáo. Lệnh không tạo Model State.

## Trạng thái kiểm thử

- Bản 1.0.34 ghép chức năng kiểm tra lỗ của 1.0.32 vào 1.0.33. Build Release của add-in và Preview, kiểm thử tự động ghép lỗ, iProperty, DXF, BOM và kiểm tra cấu trúc MSI đều đạt. Chưa cài đặt MSI hoặc chạy bản 1.0.34 trong Inventor.
- Build add-in và UI Preview thành công, 0 cảnh báo/0 lỗi; bộ validation DXF/BOM đã chạy qua, gồm subclass marker MTEXT/TEXT, handle/owner/count/unique-name của bảng DXF, ba vị trí MTEXT với nhãn đỏ bật hoặc tắt, text style `Text_Mark_CNC`, lọc kết hợp vật liệu/độ dày, nhãn đầu hàng 700/35/100 và ghi màu layer.
- MSI đóng gói quy tắc iLogic đổi hệ số K. Quá trình biên dịch C# không kiểm tra nội dung quy tắc này.
- Bản 1.0.33 đã được thử qua phiên tự động hóa Inventor 2027 với hai loại chi tiết tấm trong một cụm lắp ráp. Thử nghiệm đã kiểm tra Custom iProperties, xuất riêng chi tiết được chọn và xuất BOM đủ hai dòng. Xem [phạm vi kiểm thử](./Skill/references/API_VERIFICATION.md#bulk-iproperties-and-selected-dxf-export-version-1033). Cần thử lại từ Ribbon sau khi cài MSI, kiểm tra lưu và mở lại tài liệu, cùng quy trình Convert STEP.
- WiX không cho phép nâng cấp cùng phiên bản. Dự án chủ động tắt cảnh báo ICE91 vì gói MSI chỉ cài cho người dùng hiện tại. Cần kiểm tra cài mới, nâng cấp, sửa và gỡ trên máy thử sạch.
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

Script đóng gói add-in và các thư viện cần thiết tại `dist\InventorDxfExporter-Setup.msi`, kiểm tra quy tắc iLogic đổi hệ số K và tự dọn tệp trung gian. Nếu tệp đích bị khóa, script lưu gói mới với số phiên bản và hậu tố riêng. Dùng đường dẫn in ở cuối nhật ký.

Tăng `ProductVersion` trong `InventorDxfExporter.csproj` một lần cho mỗi đợt thay đổi. Script dùng cùng phiên bản cho DLL và MSI. Tham số `-ProductVersion` chỉ thay đổi phiên bản của lần đóng gói đó.

### Cài đặt, gỡ cài đặt và sửa

Đóng Inventor rồi mở tệp MSI bằng cách nhấp đúp hoặc chạy lệnh sau.

```powershell
msiexec.exe /i .\dist\InventorDxfExporter-Setup.msi
```

Màn hình đầu tiên hiển thị **Phiên bản**, **Ngày đóng gói** (`dd/MM/yyyy`) và **Tác giả** (PiDiDii). Ba nút luôn hiển thị. Trình cài đặt chỉ bật những thao tác phù hợp với phiên bản đã cài cho tài khoản Windows hiện tại.

| Nút | Cách dùng |
| --- | --- |
| **Cài đặt** | Mở gói mới để cài lần đầu hoặc nâng cấp từ phiên bản thấp hơn. Chọn thư mục chứa DLL rồi làm theo hướng dẫn. |
| **Gỡ cài đặt** | Mở lại đúng gói MSI đã cài để gỡ add-in. Cấu hình trong `%APPDATA%\Inventor_DXF_Exporter` được giữ lại. |
| **Sửa** | Mở lại đúng gói MSI đã cài để khôi phục các tệp bị thiếu. |

MSI tự đặt tệp `.addin` vào thư mục Addins của Inventor. Sau khi cài hoặc sửa, mở lại Inventor và kiểm tra phiên bản tại **DXF Exporter → Thông tin** trên Ribbon.

Trong trình đơn Bắt đầu của Windows, chọn **Inventor DXF Exporter Pro - Hướng dẫn** để mở [hướng dẫn nhanh](./Installer/Guide.txt) hoặc **Gỡ cài đặt Inventor DXF Exporter Pro** để gỡ add-in. Bạn cũng có thể gỡ từ danh sách ứng dụng đã cài đặt của Windows.

Manifest dùng `<LoadAutomatically>1</LoadAutomatically>` và `<LoadBehavior>1</LoadBehavior>` để tự nạp add-in khi mở tài liệu. `LoadBehavior=10` nghĩa là chỉ nạp theo yêu cầu trong Add-In Manager/API.

## Kiểm tra tự động

Sau khi đóng gói, kiểm tra thông tin tệp, phiên bản DLL, ba nút và các thông báo trong MSI. Lệnh này chỉ đọc bộ cài.

```powershell
.\Tests\InstallerValidation.ps1
```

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

Xem [danh sách chi tiết](./docs/BOM-Danh-sach.png), [thiết lập Excel](./docs/BOM-Thiet-lap.png) và [bảng kiểm tra trước khi xuất](./docs/BOM-Cong-doan.png). Các ảnh dùng dữ liệu minh họa.

1. Mở Assembly tổng của một tủ, bấm **Xuất BOM** rồi chọn mẫu `.xlsx` và thư mục lưu. Kiểm tra tên đơn hàng và số tủ. Nếu Stock Number trống hoặc chứa mã, nhập số nguyên dương cho lần xuất này. Việc sửa hai ô trên cửa sổ BOM không đổi iProperties gốc.
2. Trong **Quản lý công đoạn**, thêm mã và tên, sửa hoặc sắp xếp thứ tự. Nhấp đúp ô **Công đoạn** của một dòng hoặc nhấn F2 để tích một hay nhiều công đoạn.
3. Để gán hàng loạt, dùng Ctrl hoặc Shift chọn nhiều dòng rồi bấm **Gán … dòng đã chọn**. Cũng có thể lọc theo vật liệu, độ dày, công đoạn hoặc tên rồi bấm **Gán … dòng đang hiện**. Chọn thêm, gỡ, thay thế hoặc xóa các công đoạn. Dấu tích ở cột **Xuất** chỉ quyết định dòng đưa vào Excel.
4. Bấm **Áp dụng công đoạn** rồi lưu Assembly trong Inventor để giữ phân công cho lần sau. Dấu * báo thay đổi chưa áp dụng. Có thể xuất từ bản phân công tạm. **Lưu cài đặt** chỉ lưu đường dẫn và bố cục Excel.
5. Lọc và tích những dòng cần xuất. Nhiều lựa chọn trong cùng một bộ lọc được kết hợp theo điều kiện “hoặc”. Các bộ lọc khác nhau áp dụng đồng thời. **Xóa bộ lọc** giữ dấu tích. **Tải lại** đọc lại Assembly, xóa bộ lọc và tích lại tất cả. Bấm **Xem kích thước** nếu cần. Chi tiết chưa trải phẳng vẫn được kê với kích thước trống và cảnh báo.
6. Giữ **Tách theo công đoạn** ở trạng thái tắt để xuất một BOM tổng hoặc BOM đã lọc. Bật tùy chọn này để tạo từng tệp theo công đoạn, sau đó chọn thêm **Vật liệu** và/hoặc **Độ dày** nếu cần. **Xem và xuất** liệt kê tên tệp, số lượng mỗi tủ, tổng theo số tủ và các tệp sẽ ghi đè. Chọn **Quay lại** để sửa phân công hoặc xuất nhóm **Chưa gán** riêng.

**Cách tính số lượng.** Cùng một tệp IPT lắp hai lần trong tủ và đi qua Cắt, Chấn sẽ có số lượng 2 ở mỗi BOM công đoạn. Với 5 tủ, mỗi tổ cần xử lý 10 cái. BOM tổng chỉ tính 10 cái. Khi chỉ lọc Cắt, chương trình chỉ tạo BOM Cắt cho các dòng được tích. Mỗi Assembly tổng lưu danh mục và phân công riêng theo đường dẫn chi tiết. Sau khi đổi tên hoặc di chuyển riêng tệp IPT, kiểm tra **Chưa gán**. Khi mở Part riêng lẻ, lệnh vẫn xuất một tệp và bỏ qua các trường của Assembly.

### Thiết lập Excel cho mẫu vật tư chính

| Ô | Nội dung |
|---|---|
| B2 | Tên hạng mục lấy từ tên tệp gốc, bỏ phần mở rộng |
| D2 | Tên đơn hàng từ Project của Assembly tổng |
| G2 | Ngày xuất dạng dd/MM/yyyy |
| J2 | Số tủ từ Stock Number, ghi dưới dạng số |
| R2 | Tên công đoạn, “Chưa gán” hoặc “Tổng hợp” |

Trên trang tính đầu tiên, chọn dòng bắt đầu 5. Dùng A cho STT, B cho Part Number, C cho kích thước, D cho độ dày, E cho vật liệu, G cho số lượng trong một tủ và Q cho ảnh nếu cần. Giữ công thức ở A, H và P. H nhân G với J2. Khi vượt 80 dòng, chương trình mở rộng bảng theo mẫu, dời phần ký duyệt và điều chỉnh vùng in. Cấu hình cũ khớp mẫu này được bổ sung D2, J2, R2 và chuyển cột ảnh từ P sang Q. Với mẫu cũ khác, kiểm tra và bật các ô mới nếu cần. Cấu hình chưa từng lưu vẫn dùng bố cục chung bắt đầu từ dòng 11.

Tên tệp tổng có dạng `BOM_<tên tài liệu>_dd-MM-yy.xlsx`. Tệp tách nhóm có thêm mã, tên công đoạn và các tiêu chí tách, ví dụ `BOM_APF5.1_CD01_Cắt_SS400_1,5mm_22-12-26.xlsx`. Bộ lọc có thể cho ra cùng tên tệp với lần xuất trước. Kiểm tra danh sách ghi đè hoặc chọn thư mục khác để giữ cả hai. Nếu hủy giữa chừng, tệp đã hoàn tất được giữ lại và chương trình liệt kê tệp còn thiếu.
