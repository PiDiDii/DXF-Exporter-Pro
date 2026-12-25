# Checklist kiểm tra trước khi phát hành

Dùng checklist này để quyết định MSI có đủ điều kiện phát hành hay chưa. Đánh dấu từng mục và lưu bằng chứng (log, ảnh chụp, tên file thử) cùng kết quả; không đánh dấu đạt chỉ dựa trên việc build thành công.

## Thông tin bản phát hành

- Người kiểm tra: ____________________
- Ngày kiểm tra: ____________________
- Phiên bản Inventor: ____________________
- Phiên bản add-in (`ProductVersion`): ____________________
- Máy / tài khoản thử: ____________________
- MSI: `dist\InventorDxfExporter-Setup.msi`

## 1. Build và gói cài đặt

- [ ] Đã tăng `ProductVersion` trong project; MSI và DLL dùng cùng phiên bản, và phiên bản cao hơn bản đang cài nếu kiểm tra nâng cấp.
- [ ] Chạy `.\build-installer.ps1` thành công; build add-in và MSI không có lỗi hoặc cảnh báo WiX ngoài các cảnh báo đã được chủ động suppress.
- [ ] MSI không còn đóng gói các rule `KiemTra_LoDongTam.vb` và `SuaHangLoat_iProperty.vb`; hai lệnh tương ứng chạy từ DLL C#.
- [ ] Ribbon Assembly có “Tiền xử lý”, “Kiểm tra lỗ”, “Xử lý” và “Thông tin”. Ribbon Part có “Xử lý” và “Thông tin”. Cả hai hiển thị phiên bản khớp với MSI. Không còn lệnh “Đổi Part Number / Browser Name”.
- [ ] MSI mới có mặt tại `dist\InventorDxfExporter-Setup.msi`; ghi nhận kích thước hoặc SHA-256 để xác định đúng file đem thử/phát hành.
- [ ] Không cài add-in bằng cách chép thư mục hoặc manifest thủ công; thử đúng luồng MSI per-user.
- [ ] Nếu phân phối ngoài phạm vi nội bộ, đã quyết định yêu cầu ký số. Nếu yêu cầu ký, xác minh chữ ký MSI hợp lệ trên máy nhận.

## 2. Cài mới và khởi động Inventor

Thực hiện trên máy thử hoặc tài khoản Windows sạch có Inventor 2027.

- [ ] Mở MSI và đối chiếu **Phiên bản** với `ProductVersion`, **Ngày đóng gói** (`dd/MM/yyyy`) với ngày tạo gói và **Tác giả** với PiDiDii.
- [ ] Kiểm tra ba nút **Cài đặt**, **Gỡ cài đặt**, **Sửa** trên cùng một màn hình. Khi chưa cài, chỉ **Cài đặt** được bật.
- [ ] Kiểm tra tiếng Việt có dấu ở các bước chọn thư mục, xác nhận, hiển thị tiến trình, hủy, báo lỗi và hoàn tất. Kiểm tra chữ không bị cắt ở mức thu phóng 100% và 150%.
- [ ] Chọn **Cài đặt** và xác nhận cài đặt thành công, không cần quyền quản trị ngoài dự kiến.
- [ ] Kiểm tra tệp `.addin` trong thư mục Addins của Inventor 2027 cho người dùng hiện tại và các DLL trong thư mục đã chọn.
- [ ] Mở **Inventor DXF Exporter Pro - Hướng dẫn** từ trình đơn Bắt đầu và kiểm tra nội dung tiếng Việt có dấu.
- [ ] Mở Inventor 2027; add-in xuất hiện trong Add-In Manager và nạp được.
- [ ] Khởi động lại Inventor và xác nhận add-in nạp tự động, Ribbon hiển thị đúng trong môi trường Assembly và Part.
- [ ] Xác nhận mục phiên bản trên Ribbon trùng với phiên bản MSI/DLL vừa cài.
- [ ] Không có lỗi load assembly/dependency, thông báo lỗi bất thường hoặc lỗi liên quan phiên bản .NET.
- [ ] Đóng/mở lại tài liệu và Inventor; xác nhận không có Ribbon trùng hoặc mất lệnh sau khi reset giao diện.

## 3. Cấu hình và lưu trữ

- [ ] Mở Settings, thay đổi một vài tùy chọn, lưu, đóng/mở lại form và xác nhận giá trị còn nguyên.
- [ ] Khởi động lại Inventor và xác nhận cấu hình JSON vẫn được đọc đúng.
- [ ] Kiểm tra cấu hình BOM: lưu/nạp lại đường dẫn mẫu, thư mục đích và ánh xạ cột.
- [ ] Nếu có cấu hình từ bản cũ, xác nhận hành vi đúng với thông báo sản phẩm: INI cũ không tự import; add-in không xóa file INI.

## 4. Smoke test chức năng trong Inventor

Chỉ dùng bản sao của assembly/part thử nghiệm; giữ nguyên file nguồn để đối chiếu.

### Convert STEP

- [ ] Chạy Convert trên STEP/assembly hợp lệ; xác nhận tiến trình hoàn tất, kết quả có thể mở và không làm hỏng file nguồn.
- [ ] Thử part đã có Flat Pattern và part cần tạo Flat Pattern.
- [ ] Thử bộ lọc tên và các chế độ Thickness/tolerance được hỗ trợ.
- [ ] Thử hủy giữa chừng; xác nhận thao tác dừng có kiểm soát và báo cáo nêu rõ kết quả.

### Sửa iProperty

- [ ] So sánh tiêu đề trong bảng, danh sách **Cột hiển thị** và mục **Tìm & thay thế**. Thử một Custom iProperty trùng tên với Part Number.
- [ ] Tạo cột tùy chỉnh, thử tìm và thay thế, kiểm tra Inventor trước và sau khi áp dụng. Chỉ hàng được chọn có giá trị mới được tạo thuộc tính.
- [ ] Sửa thuộc tính dạng số, ngày, đúng/sai và văn bản. Kiểm tra kiểu sau khi lưu và mở lại. Thử dữ liệu sai kiểu và chỉnh sửa đồng thời trong Inventor.

### Xuất DXF

- [ ] Hủy trong bộ lọc trước khi thu thập kích thước. Thử lại, bấm **Xuất DXF chi tiết đã chọn** và xác nhận chỉ thu thập một lần cho các hàng được tích đang hiển thị. Kiểm tra cảnh báo trước khi xuất.
- [ ] Trong bảng lọc rộng, chọn vật liệu hoặc độ dày và xác nhận droplist còn lại chỉ hiện lựa chọn có tồn tại trong dữ liệu (ví dụ ZAM chỉ hiện độ dày dùng ZAM); danh sách part cập nhật tức thời. Thử chọn tất cả/bỏ chọn và chọn/bỏ chọn từng chi tiết.
- [ ] Xuất DXF cho part có Flat Pattern; mở DXF và kiểm tra hình dạng, đơn vị/kích thước, layer, bend marks và TEXT theo cấu hình.
- [ ] Mở DXF xuất (đặc biệt file gộp) bằng ZWCAD 2026; xác nhận file đọc được, hình học/MTEXT/TEXT hiển thị đúng và ghi nhận phiên bản DXF trong header là AC1024 (AutoCAD 2010). Nếu lỗi, giữ lại file DXF mẫu và log để phân tích.
- [ ] Với file gộp, xác nhận entity và TABLE/SYMBOL records có handle/owner duy nhất hợp lệ, không có tên LAYER/STYLE trùng, table count chính xác và `$HANDSEED` lớn hơn mọi handle đã dùng.
- [ ] Bật ghép DXF; kiểm tra mỗi hàng trong bố cục kết hợp có nhãn độ dày/vật liệu, chỉ chứa một nhóm vật liệu + độ dày, đúng thứ tự vật liệu A–Z/độ dày/số lượng, khoảng cách sheet, giới hạn sheet mỗi hàng, các part được chọn và tên file theo mẫu.
- [ ] Chọn màu ACI riêng cho một số layer, xuất DXF tách và gộp, rồi mở bằng CAD để xác nhận màu layer đúng và cài đặt còn sau khi khởi động lại.
- [ ] Bật chèn MTEXT thông tin; xác nhận Độ dày, Số lượng, Vật liệu và Part Number nằm trong cùng một MTEXT; kiểm tra DXF dùng phiên bản 2010.
- [ ] Bật “Chèn Part Number (TEXT_MARK) vào tâm chi tiết”; kiểm tra tâm chi tiết chỉ có Part Number thuần (không kèm số lượng), nằm trên layer `TEXT_MARK` và dùng text style `Text_Mark_CNC`. Kiểm tra cỡ chữ tự co trên chi tiết nhỏ.
- [ ] Khi gộp, xác nhận DXF lẻ được tạo mặc định. Bật “Xóa DXF lẻ sau khi gộp xong” và xác nhận chỉ DXF lẻ cũ của lần xuất này bị xóa, file gộp vẫn còn.
- [ ] Với Assembly `.iam`, xác nhận tên file gộp là `<Tên file>_<Vật liệu>_<Độ dày>_Merged.dxf`; trường có nhiều giá trị phải ghi `Mixed`.
- [ ] Mở bảng chọn màu ACI và xác nhận cửa sổ/ô màu đủ rộng để đọc rõ, không bị co text.
- [ ] Chọn màu từ bảng palette ACI trong cài đặt Layer DXF; xác nhận màu hiện tại được đánh dấu, "Mặc định" xóa lựa chọn và Hủy không đổi màu.
- [ ] Nếu cùng tên layer xung đột cấu hình, xác nhận định nghĩa đầu tiên được dùng và cảnh báo được trả về.
- [ ] Thử part thiếu Flat Pattern, suppressed, chưa lưu, thiếu material/thickness và reference lỗi; xác nhận từng trường hợp được xử lý/báo cáo rõ, không làm hỏng assembly.
- [ ] Thử tên trùng, file đích đã tồn tại và lựa chọn overwrite/skip; xác nhận file cũ không bị thay sai.
- [ ] Xác nhận DXF lỗi/không hợp lệ không thay thế file đích hợp lệ.
- [ ] Bend rời có thể tiếp tục được giữ nguyên; đây là hành vi đã được người dùng chấp thuận, không xem là blocker phát hành.

### BOM và metadata

- [ ] Kiểm tra Project ở D2, Stock Number dạng số ở J2, tên công đoạn ở R2. Thử số tủ trống, bằng 0, có chữ và có số 0 ở đầu.
- [ ] Gán một IPT lặp lại cho hai công đoạn. Kiểm tra số lượng tại mỗi công đoạn và BOM tổng. Lưu, mở lại Assembly và kiểm tra cùng IPT trong Assembly khác.
- [ ] Thử gán theo dòng tô chọn và theo dòng đang hiện, lọc nhiều công đoạn kết hợp vật liệu và độ dày. Kiểm tra nhóm chưa gán, từ chối ghi đè và hủy giữa đợt xuất.
- [ ] Với mẫu vật tư chính, kiểm tra ảnh ở Q, công thức A/H/P, vùng in và chữ ký cho BOM dưới và trên 80 dòng.
- [ ] Mở cấu hình cũ, kiểm tra đường dẫn, địa chỉ ô và ánh xạ. Bật tắt ảnh từ cả hai tab. Thử cột trùng và ô tiêu đề nằm trong vùng ghi.
- [ ] Kết hợp SS400 với 1,5 mm, chọn thêm nhiều giá trị, tìm theo tên tệp, thay đổi thứ tự và bỏ chọn từng dòng. Xác nhận chỉ một tệp được ghi, đúng dòng hiện và được tích, STT liên tục, tổng số lượng chính xác.
- [ ] Xem kích thước rồi đổi lọc và xóa bộ lọc. Kiểm tra các dòng ẩn còn nguyên, số đo được dùng lại và “Tải lại” đưa danh sách về trạng thái chọn tất cả.
- [ ] Kiểm tra cảnh báo chi tiết không có Flat Pattern hoặc thiếu ảnh. Đo thời gian trên cùng cụm với ảnh bật và tắt, xuất đủ và có lọc.
- [ ] Xuất BOM từ assembly/part mẫu; xác nhận số lượng, tên, kích thước, độ dày/vật liệu và ánh xạ vào đúng ô.
- [ ] Mở workbook kết quả; xác nhận sheet khác, định dạng và các ô không ánh xạ trong template được giữ nguyên.
- [ ] Xác nhận tên `BOM_<tên tài liệu>_dd-MM-yy.xlsx`. Thử xuất lại trong ngày, từ chối rồi đồng ý ghi đè, thử tệp đích bị khóa và tệp đích trùng mẫu.
- [ ] Xác nhận Xuất DXF không cập nhật Description/Thickness và không lưu part nguồn.
- [ ] Bỏ chọn các layer DXF, đặc biệt `IV_TOOL_CENTER`; xác nhận entity và tên layer đều không còn trong DXF đầu ra khi mở bằng CAD.
- [ ] Trong Assembly, chạy **Sửa Iproperty** từ Ribbon. Xác nhận cửa sổ mở đúng, xử lý dữ liệu và đóng an toàn.
- [ ] Thử BOM sau DXF nếu bật; xác nhận BOM phản ánh trạng thái sau thao tác DXF.

### Kiểm tra lỗ và bu lông

- [ ] Kiểm tra ba ngưỡng mặc định 0,05 / 3 / 30 mm và thay đổi từng ngưỡng. Đối chiếu giá trị áp dụng trên báo cáo và CSV.
- [ ] Đảo ØA và ØB cho cùng kết quả. Mỗi cặp chỉ tính một lần. Ba tấm chung trục có hai cặp liền kề và một vị trí bu lông.
- [ ] Kiểm tra tìm từng cặp, hiện màu toàn bộ và xóa màu từ Ribbon sau khi đóng báo cáo. Mở lại Design View `KiemTraLo` không tạo thêm khung nhìn hay Model State.

## 5. Nâng cấp, sửa và gỡ cài đặt

- [ ] Cài MSI vào thư mục mặc định và một thư mục tùy chọn; xác nhận manifest trỏ đúng đến DLL trong thư mục đã chọn.
- [ ] Mở lại đúng MSI đã cài. Kiểm tra **Cài đặt** bị vô hiệu hóa, **Gỡ cài đặt** và **Sửa** được bật.
- [ ] Tạm di chuyển `Guide.txt` khỏi thư mục cài đặt trên máy thử. Chọn **Sửa** và xác nhận tệp được khôi phục đúng chỗ.
- [ ] Chọn **Gỡ cài đặt**, hủy trước khi thực hiện và kiểm tra add-in còn nguyên. Thử lại và xác nhận gỡ thành công.
- [ ] Cài phiên bản cũ rồi mở MSI có `ProductVersion` cao hơn. Chọn **Cài đặt** và xác nhận chỉ còn bản mới, add-in vẫn nạp được.
- [ ] Mở lại gói cũ sau khi nâng cấp và kiểm tra thông báo tiếng Việt ngăn hạ phiên bản.
- [ ] Kiểm tra dependency/manifest sau nâng cấp là phiên bản mới; không còn file payload cũ gây lỗi.
- [ ] Xác nhận cấu hình người dùng sau nâng cấp theo chính sách mong muốn; ghi lại nếu cấu hình được giữ hoặc cần thiết lập lại.
- [ ] Thử gỡ qua danh sách ứng dụng đã cài đặt của Windows và qua lối tắt **Gỡ cài đặt Inventor DXF Exporter Pro** trong trình đơn Bắt đầu. Cài lại giữa hai lần thử.
- [ ] Xác nhận payload/manifest và lối tắt Start Menu được gỡ, Inventor không còn nạp add-in, còn cấu hình người dùng trong `%APPDATA%\Inventor_DXF_Exporter` được giữ nguyên.
- [ ] Cài lại MSI sau khi gỡ; xác nhận có thể cài và nạp lại bình thường.

## 6. Chạy kiểm tra tự động và kết luận

- [ ] Chạy `dotnet run --project .\Tests\DxfProcessorValidation\DxfProcessorValidation.csproj`; kết quả đạt.
- [ ] Lưu log build MSI, kết quả test tự động và bằng chứng smoke test trong Inventor.
- [ ] Không còn lỗi nghiêm trọng/cao chưa xử lý; các giới hạn đã biết được ghi rõ và không mâu thuẫn với nội dung quảng bá.

**Kết luận phát hành:** [ ] Đạt [ ] Chưa đạt  
**Mục còn mở / lý do chưa đạt:** ____________________________________________  
**Người duyệt:** ____________________ **Ngày:** ____________________

## Ghi chú hiện tại của dự án

- Build add-in và MSI, cùng bộ kiểm tra tự động, đã đạt trên môi trường phát triển. ICE40/ICE61 đã được xử lý; ICE91 được suppress có chủ đích vì gói chỉ cài vào thư mục per-user phù hợp với cấu hình MSI.
- Cần hoàn thành kiểm thử cài/nâng cấp/gỡ trên máy thử và smoke test Inventor 2027 trước khi kết luận phát hành.
- MSI hiện chưa được ký số. Việc ký có cần thiết hay không phụ thuộc phạm vi phân phối và chính sách của đơn vị nhận.
- Chọn part theo Selection Set hiện hành và tự cập nhật metadata khi người dùng lưu part chưa được triển khai; xác nhận đây không phải cam kết của bản phát hành hoặc xử lý trước khi quảng bá tính năng đó.
