' Chay MOT luot kiem backend roi thoat. Tac vu theo lich goi file nay, khong goi
' powershell.exe truc tiep.
'
' Vi sao phai qua VBS: tac vu chay bang token tuong tac (can the, de bat duoc Docker
' Desktop va de may doc song trong phien nguoi dung), ma `powershell.exe -WindowStyle
' Hidden` van NHAY cua so mot nhip. Hai phut mot cai nhay thi khong ai chiu duoc, roi tac
' vu se bi tat di bang tay va moi thu quay ve nhu cu. VBS thi an hoan toan.
'
' Tham so thu ba = True: cho lenh chay xong moi thoat, de thoi gian chay cua tac vu la
' thoi gian that. Khong cho thi tac vu luc nao cung "xong sau 0 giay" va ca phan
' ExecutionTimeLimit thanh vo nghia.
Set sh = CreateObject("WScript.Shell")
sh.Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -File ""C:\Packing\StoreCheckingApi\tools\keep-backend-up.ps1"" -Quiet", 0, True
