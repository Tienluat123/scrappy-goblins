# Quy ước tài liệu

Áp dụng cho tài liệu, sơ đồ và cấu hình trong `docs/`.

## Cách làm việc

- Dùng [technical-documentation](../.agents/skills/technical-documentation/SKILL.md) khi tạo, sửa hoặc review tài liệu. Skill là nơi định nghĩa nguyên tắc viết và nguồn thông tin chính thức.
- Khi tạo hoặc sửa sơ đồ, dùng thêm [technical-diagram-design](../.agents/skills/technical-diagram-design/SKILL.md).
- Giữ phạm vi, owner, deadline và trạng thái nghiệm thu theo quyết định hiện hành. Nhiệm vụ docs không cho phép sửa Unity, gameplay hoặc backend; cập nhật dịch vụ ngoài theo phạm vi người dùng giao.

## Tổ chức tài liệu kỹ thuật

Trong `technical-design/`, đặt kiến trúc/trách nhiệm/dependency ở `architecture/`, schema/interface ở `contracts/`, cấu hình project/scene ở `unity/` và biên bản review ở `reviews/`. Giữ tên file và cập nhật liên kết tương đối khi di chuyển.

## Ngôn ngữ và trình bày

- Dùng tiếng Việt, giữ tên module, API, identifier và nhãn sơ đồ bằng tiếng Anh. Giữ ngôn ngữ tài liệu cũ khi sửa nhỏ nếu không được yêu cầu dịch. Ghi chú GitHub Issues/PR dùng tiếng Anh khi được phép cập nhật.
- Viết tự nhiên, ngắn và rõ; hạn chế gạch đầu dòng hoặc câu ngắt vụn không cần thiết. Giữ dấu câu có ý nghĩa và cú pháp Markdown.
- Mỗi đoạn liền ý nằm trên một dòng vật lý để editor tự wrap. Giữ xuống dòng cần thiết trong bảng, danh sách và code.
- Với khái niệm khó, dùng một tình huống dự án ngắn khi cần; không thêm ví dụ cho mọi mục hoặc ép số dòng.
- Tách từng chức năng/contract, mỗi bảng phục vụ một việc. Không nối nhiều chữ ký hàm trong ô bảng; gom các hàm của cùng interface trong một khối code, có dòng trống giữa các hàm và mỗi tham số một dòng.
- Một H1, ưu tiên H2/H3, code fence có ngôn ngữ và liên kết tương đối. Sơ đồ có một ý chính, nhãn ngắn; SVG lưu trong `docs/assets/diagrams/` khi cần.

## Kiểm tra

- Áp dụng `.markdownlint.json`, kiểm tra liên kết và hình render khi đổi sơ đồ. Lint đạt không chứng minh sản phẩm hoạt động hoặc thiết kế đã được duyệt.
- Báo kết quả chỉnh sửa và điểm còn mở trong câu trả lời, không chèn báo cáo thực thi vào tài liệu. Chỉ ghi PASS/Approved khi có bằng chứng phù hợp.
