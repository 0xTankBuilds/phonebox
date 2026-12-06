// PhoneBox interface translations for the app's own update over the paired link (#1274). See docs/DEVELOPMENT.md for the locale checks.
// Loads after locale-zz-night.js and uses its deep merge, for the same reason (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "status.updateTap": "⬆ {version}: tap to update",
      "appUpdate.downloading": "⬆ Getting the update from the computer…",
      "appUpdate.permission": "Allow PhoneBox to install apps, then tap the update again",
      "appUpdate.none": "The computer has no newer app to send",
      "appUpdate.failed": "The app update failed. Try again, or plug in USB to update",
      "appUpdate.confirm": "⬆ Confirm the install on the screen",
      "appUpdate.pinned": "Unpin the panel to update: Android hides the install screens while it is pinned",
      "appUpdate.preparing": "The computer is still preparing the update. Tap again in a minute"
    }
  },
  "tr": {
    "strings": {
      "status.updateTap": "⬆ {version}: güncellemek için dokunun",
      "appUpdate.downloading": "⬆ Güncelleme bilgisayardan alınıyor…",
      "appUpdate.permission": "PhoneBox’ın uygulama yüklemesine izin verin, sonra güncellemeye yeniden dokunun",
      "appUpdate.none": "Bilgisayarda gönderilecek daha yeni bir uygulama yok",
      "appUpdate.failed": "Uygulama güncellenemedi. Yeniden deneyin veya güncellemek için USB takın",
      "appUpdate.confirm": "⬆ Yüklemeyi ekranda onaylayın",
      "appUpdate.pinned": "Güncellemek için panelin sabitlemesini kaldırın: Android, sabitliyken yükleme ekranlarını gizler",
      "appUpdate.preparing": "Bilgisayar güncellemeyi hâlâ hazırlıyor. Bir dakika sonra yeniden dokunun"
    }
  },
  "de": {
    "strings": {
      "status.updateTap": "⬆ {version}: zum Aktualisieren tippen",
      "appUpdate.downloading": "⬆ Update wird vom Computer geholt…",
      "appUpdate.permission": "Erlaube PhoneBox, Apps zu installieren, und tippe dann erneut auf das Update",
      "appUpdate.none": "Der Computer hat keine neuere App zum Senden",
      "appUpdate.failed": "Das App-Update ist fehlgeschlagen. Versuche es erneut oder stecke USB an, um zu aktualisieren",
      "appUpdate.confirm": "⬆ Bestätige die Installation auf dem Bildschirm",
      "appUpdate.pinned": "Löse die Fixierung des Panels, um zu aktualisieren: Android blendet die Installationsbildschirme aus, solange es fixiert ist",
      "appUpdate.preparing": "Der Computer bereitet das Update noch vor. Tippe in einer Minute erneut"
    }
  },
  "fr": {
    "strings": {
      "status.updateTap": "⬆ {version} : touchez pour mettre à jour",
      "appUpdate.downloading": "⬆ Récupération de la mise à jour depuis l’ordinateur…",
      "appUpdate.permission": "Autorisez PhoneBox à installer des applis, puis touchez de nouveau la mise à jour",
      "appUpdate.none": "L’ordinateur n’a pas d’appli plus récente à envoyer",
      "appUpdate.failed": "La mise à jour de l’appli a échoué. Réessayez, ou branchez l’USB pour mettre à jour",
      "appUpdate.confirm": "⬆ Confirmez l’installation à l’écran",
      "appUpdate.pinned": "Désépinglez le panneau pour mettre à jour : Android masque les écrans d’installation tant qu’il est épinglé",
      "appUpdate.preparing": "L’ordinateur prépare encore la mise à jour. Touchez de nouveau dans une minute"
    }
  },
  "es": {
    "strings": {
      "status.updateTap": "⬆ {version}: toca para actualizar",
      "appUpdate.downloading": "⬆ Obteniendo la actualización del ordenador…",
      "appUpdate.permission": "Permite que PhoneBox instale aplicaciones y vuelve a tocar la actualización",
      "appUpdate.none": "El ordenador no tiene una app más reciente que enviar",
      "appUpdate.failed": "No se pudo actualizar la app. Inténtalo de nuevo o conecta el USB para actualizar",
      "appUpdate.confirm": "⬆ Confirma la instalación en la pantalla",
      "appUpdate.pinned": "Desfija el panel para actualizar: Android oculta las pantallas de instalación mientras está fijado",
      "appUpdate.preparing": "El ordenador aún está preparando la actualización. Vuelve a tocar en un minuto"
    }
  },
  "it": {
    "strings": {
      "status.updateTap": "⬆ {version}: tocca per aggiornare",
      "appUpdate.downloading": "⬆ Download dell’aggiornamento dal computer…",
      "appUpdate.permission": "Consenti a PhoneBox di installare app, poi tocca di nuovo l’aggiornamento",
      "appUpdate.none": "Il computer non ha un’app più recente da inviare",
      "appUpdate.failed": "Aggiornamento dell’app non riuscito. Riprova o collega l’USB per aggiornare",
      "appUpdate.confirm": "⬆ Conferma l’installazione sullo schermo",
      "appUpdate.pinned": "Sblocca il pannello per aggiornare: Android nasconde le schermate di installazione finché è bloccato",
      "appUpdate.preparing": "Il computer sta ancora preparando l’aggiornamento. Tocca di nuovo tra un minuto"
    }
  },
  "pt": {
    "strings": {
      "status.updateTap": "⬆ {version}: toque para atualizar",
      "appUpdate.downloading": "⬆ A obter a atualização do computador…",
      "appUpdate.permission": "Permita que o PhoneBox instale apps e toque novamente na atualização",
      "appUpdate.none": "O computador não tem uma app mais recente para enviar",
      "appUpdate.failed": "A atualização da app falhou. Tente novamente ou ligue o USB para atualizar",
      "appUpdate.confirm": "⬆ Confirme a instalação no ecrã",
      "appUpdate.pinned": "Desafixe o painel para atualizar: o Android esconde os ecrãs de instalação enquanto está fixado",
      "appUpdate.preparing": "O computador ainda está a preparar a atualização. Toque novamente daqui a um minuto"
    }
  },
  "pt-BR": {
    "strings": {
      "status.updateTap": "⬆ {version}: toque para atualizar",
      "appUpdate.downloading": "⬆ Baixando a atualização do computador…",
      "appUpdate.permission": "Permita que o PhoneBox instale apps e toque na atualização de novo",
      "appUpdate.none": "O computador não tem um app mais novo para enviar",
      "appUpdate.failed": "A atualização do app falhou. Tente de novo ou conecte o USB para atualizar",
      "appUpdate.confirm": "⬆ Confirme a instalação na tela",
      "appUpdate.pinned": "Desafixe o painel para atualizar: o Android esconde as telas de instalação enquanto ele está fixado",
      "appUpdate.preparing": "O computador ainda está preparando a atualização. Toque de novo daqui a um minuto"
    }
  },
  "ro": {
    "strings": {
      "status.updateTap": "⬆ {version}: atinge pentru actualizare",
      "appUpdate.downloading": "⬆ Se preia actualizarea de la computer…",
      "appUpdate.permission": "Permite PhoneBox să instaleze aplicații, apoi atinge din nou actualizarea",
      "appUpdate.none": "Computerul nu are o aplicație mai nouă de trimis",
      "appUpdate.failed": "Actualizarea aplicației a eșuat. Încearcă din nou sau conectează USB pentru actualizare",
      "appUpdate.confirm": "⬆ Confirmă instalarea pe ecran",
      "appUpdate.pinned": "Anulează fixarea panoului pentru actualizare: Android ascunde ecranele de instalare cât timp este fixat",
      "appUpdate.preparing": "Computerul încă pregătește actualizarea. Atinge din nou peste un minut"
    }
  },
  "nl": {
    "strings": {
      "status.updateTap": "⬆ {version}: tik om bij te werken",
      "appUpdate.downloading": "⬆ Update wordt van de computer opgehaald…",
      "appUpdate.permission": "Sta PhoneBox toe apps te installeren en tik daarna opnieuw op de update",
      "appUpdate.none": "De computer heeft geen nieuwere app om te sturen",
      "appUpdate.failed": "Bijwerken van de app is mislukt. Probeer het opnieuw of sluit USB aan om bij te werken",
      "appUpdate.confirm": "⬆ Bevestig de installatie op het scherm",
      "appUpdate.pinned": "Maak het paneel los om bij te werken: Android verbergt de installatieschermen zolang het is vastgezet",
      "appUpdate.preparing": "De computer is de update nog aan het voorbereiden. Tik over een minuut opnieuw"
    }
  },
  "pl": {
    "strings": {
      "status.updateTap": "⬆ {version}: dotknij, aby zaktualizować",
      "appUpdate.downloading": "⬆ Pobieranie aktualizacji z komputera…",
      "appUpdate.permission": "Zezwól PhoneBox na instalowanie aplikacji, a potem ponownie dotknij aktualizacji",
      "appUpdate.none": "Komputer nie ma nowszej aplikacji do wysłania",
      "appUpdate.failed": "Aktualizacja aplikacji nie powiodła się. Spróbuj ponownie lub podłącz USB, aby zaktualizować",
      "appUpdate.confirm": "⬆ Potwierdź instalację na ekranie",
      "appUpdate.pinned": "Odepnij panel, aby zaktualizować: Android ukrywa ekrany instalacji, gdy jest przypięty",
      "appUpdate.preparing": "Komputer wciąż przygotowuje aktualizację. Dotknij ponownie za minutę"
    }
  },
  "ru": {
    "strings": {
      "status.updateTap": "⬆ {version}: нажмите, чтобы обновить",
      "appUpdate.downloading": "⬆ Получение обновления с компьютера…",
      "appUpdate.permission": "Разрешите PhoneBox устанавливать приложения, затем снова нажмите на обновление",
      "appUpdate.none": "На компьютере нет более новой версии приложения",
      "appUpdate.failed": "Не удалось обновить приложение. Повторите попытку или подключите USB для обновления",
      "appUpdate.confirm": "⬆ Подтвердите установку на экране",
      "appUpdate.pinned": "Открепите панель, чтобы обновить: пока она закреплена, Android скрывает экраны установки",
      "appUpdate.preparing": "Компьютер ещё готовит обновление. Нажмите снова через минуту"
    }
  },
  "el": {
    "strings": {
      "status.updateTap": "⬆ {version}: πατήστε για ενημέρωση",
      "appUpdate.downloading": "⬆ Λήψη της ενημέρωσης από τον υπολογιστή…",
      "appUpdate.permission": "Επιτρέψτε στο PhoneBox να εγκαθιστά εφαρμογές και πατήστε ξανά την ενημέρωση",
      "appUpdate.none": "Ο υπολογιστής δεν έχει νεότερη εφαρμογή για αποστολή",
      "appUpdate.failed": "Η ενημέρωση της εφαρμογής απέτυχε. Δοκιμάστε ξανά ή συνδέστε USB για ενημέρωση",
      "appUpdate.confirm": "⬆ Επιβεβαιώστε την εγκατάσταση στην οθόνη",
      "appUpdate.pinned": "Ξεκαρφιτσώστε τον πίνακα για ενημέρωση: το Android κρύβει τις οθόνες εγκατάστασης όσο είναι καρφιτσωμένος",
      "appUpdate.preparing": "Ο υπολογιστής ετοιμάζει ακόμα την ενημέρωση. Πατήστε ξανά σε ένα λεπτό"
    }
  },
  "vi": {
    "strings": {
      "status.updateTap": "⬆ {version}: chạm để cập nhật",
      "appUpdate.downloading": "⬆ Đang lấy bản cập nhật từ máy tính…",
      "appUpdate.permission": "Cho phép PhoneBox cài đặt ứng dụng, rồi chạm lại vào bản cập nhật",
      "appUpdate.none": "Máy tính không có ứng dụng mới hơn để gửi",
      "appUpdate.failed": "Cập nhật ứng dụng thất bại. Hãy thử lại hoặc cắm USB để cập nhật",
      "appUpdate.confirm": "⬆ Xác nhận cài đặt trên màn hình",
      "appUpdate.pinned": "Bỏ ghim bảng điều khiển để cập nhật: Android ẩn các màn hình cài đặt khi đang ghim",
      "appUpdate.preparing": "Máy tính vẫn đang chuẩn bị bản cập nhật. Hãy chạm lại sau một phút"
    }
  },
  "zh": {
    "strings": {
      "status.updateTap": "⬆ {version}：点按即可更新",
      "appUpdate.downloading": "⬆ 正在从电脑获取更新…",
      "appUpdate.permission": "请允许 PhoneBox 安装应用，然后再次点按更新",
      "appUpdate.none": "电脑上没有更新版本的应用可发送",
      "appUpdate.failed": "应用更新失败。请重试，或连接 USB 进行更新",
      "appUpdate.confirm": "⬆ 请在屏幕上确认安装",
      "appUpdate.pinned": "请取消固定面板后再更新：固定期间 Android 会隐藏安装界面",
      "appUpdate.preparing": "电脑仍在准备更新。请一分钟后再点按"
    }
  },
  "ja": {
    "strings": {
      "status.updateTap": "⬆ {version}：タップして更新",
      "appUpdate.downloading": "⬆ コンピューターから更新を取得中…",
      "appUpdate.permission": "PhoneBox にアプリのインストールを許可してから、もう一度更新をタップしてください",
      "appUpdate.none": "コンピューターに送信できる新しいアプリはありません",
      "appUpdate.failed": "アプリを更新できませんでした。もう一度試すか、USB を接続して更新してください",
      "appUpdate.confirm": "⬆ 画面でインストールを確認してください",
      "appUpdate.pinned": "更新するにはパネルの固定を解除してください。固定中は Android がインストール画面を表示しません",
      "appUpdate.preparing": "コンピューターはまだ更新を準備中です。1 分後にもう一度タップしてください"
    }
  },
  "ko": {
    "strings": {
      "status.updateTap": "⬆ {version}: 탭하여 업데이트",
      "appUpdate.downloading": "⬆ 컴퓨터에서 업데이트를 받는 중…",
      "appUpdate.permission": "PhoneBox의 앱 설치를 허용한 뒤 업데이트를 다시 탭하세요",
      "appUpdate.none": "컴퓨터에 보낼 새 앱이 없습니다",
      "appUpdate.failed": "앱을 업데이트하지 못했습니다. 다시 시도하거나 USB를 연결해 업데이트하세요",
      "appUpdate.confirm": "⬆ 화면에서 설치를 확인하세요",
      "appUpdate.pinned": "업데이트하려면 패널 고정을 해제하세요. 고정 중에는 Android가 설치 화면을 숨깁니다",
      "appUpdate.preparing": "컴퓨터가 아직 업데이트를 준비하고 있습니다. 1분 뒤에 다시 탭하세요"
    }
  },
  "id": {
    "strings": {
      "status.updateTap": "⬆ {version}: ketuk untuk memperbarui",
      "appUpdate.downloading": "⬆ Mengambil pembaruan dari komputer…",
      "appUpdate.permission": "Izinkan PhoneBox memasang aplikasi, lalu ketuk pembaruan lagi",
      "appUpdate.none": "Komputer tidak punya aplikasi yang lebih baru untuk dikirim",
      "appUpdate.failed": "Pembaruan aplikasi gagal. Coba lagi, atau colokkan USB untuk memperbarui",
      "appUpdate.confirm": "⬆ Konfirmasi pemasangan di layar",
      "appUpdate.pinned": "Lepas sematan panel untuk memperbarui: Android menyembunyikan layar pemasangan selama disematkan",
      "appUpdate.preparing": "Komputer masih menyiapkan pembaruan. Ketuk lagi dalam semenit"
    }
  },
  "th": {
    "strings": {
      "status.updateTap": "⬆ {version}: แตะเพื่ออัปเดต",
      "appUpdate.downloading": "⬆ กำลังรับอัปเดตจากคอมพิวเตอร์…",
      "appUpdate.permission": "อนุญาตให้ PhoneBox ติดตั้งแอป แล้วแตะอัปเดตอีกครั้ง",
      "appUpdate.none": "คอมพิวเตอร์ไม่มีแอปเวอร์ชันใหม่กว่าที่จะส่ง",
      "appUpdate.failed": "อัปเดตแอปไม่สำเร็จ ลองอีกครั้ง หรือเสียบ USB เพื่ออัปเดต",
      "appUpdate.confirm": "⬆ ยืนยันการติดตั้งบนหน้าจอ",
      "appUpdate.pinned": "เลิกปักหมุดแผงเพื่ออัปเดต: Android จะซ่อนหน้าจอติดตั้งขณะปักหมุดอยู่",
      "appUpdate.preparing": "คอมพิวเตอร์ยังเตรียมอัปเดตอยู่ แตะอีกครั้งในอีกหนึ่งนาที"
    }
  },
  "uk": {
    "strings": {
      "status.updateTap": "⬆ {version}: торкніться, щоб оновити",
      "appUpdate.downloading": "⬆ Отримання оновлення з комп’ютера…",
      "appUpdate.permission": "Дозвольте PhoneBox встановлювати застосунки, потім знову торкніться оновлення",
      "appUpdate.none": "На комп’ютері немає новішого застосунку для надсилання",
      "appUpdate.failed": "Не вдалося оновити застосунок. Спробуйте ще раз або під’єднайте USB для оновлення",
      "appUpdate.confirm": "⬆ Підтвердьте встановлення на екрані",
      "appUpdate.pinned": "Відкріпіть панель, щоб оновити: поки її закріплено, Android приховує екрани встановлення",
      "appUpdate.preparing": "Комп’ютер ще готує оновлення. Торкніться знову за хвилину"
    }
  },
  "hi": {
    "strings": {
      "status.updateTap": "⬆ {version}: अपडेट करने के लिए टैप करें",
      "appUpdate.downloading": "⬆ कंप्यूटर से अपडेट लिया जा रहा है…",
      "appUpdate.permission": "PhoneBox को ऐप इंस्टॉल करने की अनुमति दें, फिर अपडेट पर दोबारा टैप करें",
      "appUpdate.none": "कंप्यूटर के पास भेजने के लिए कोई नया ऐप नहीं है",
      "appUpdate.failed": "ऐप अपडेट नहीं हो सका। फिर से कोशिश करें, या अपडेट करने के लिए USB लगाएँ",
      "appUpdate.confirm": "⬆ स्क्रीन पर इंस्टॉल की पुष्टि करें",
      "appUpdate.pinned": "अपडेट करने के लिए पैनल को अनपिन करें: पिन रहने तक Android इंस्टॉल स्क्रीन छिपा देता है",
      "appUpdate.preparing": "कंप्यूटर अभी अपडेट तैयार कर रहा है। एक मिनट बाद फिर से टैप करें"
    }
  },
  "cs": {
    "strings": {
      "status.updateTap": "⬆ {version}: klepnutím aktualizujete",
      "appUpdate.downloading": "⬆ Stahování aktualizace z počítače…",
      "appUpdate.permission": "Povolte aplikaci PhoneBox instalovat aplikace a pak znovu klepněte na aktualizaci",
      "appUpdate.none": "Počítač nemá novější aplikaci k odeslání",
      "appUpdate.failed": "Aktualizace aplikace se nezdařila. Zkuste to znovu, nebo připojte USB a aktualizujte",
      "appUpdate.confirm": "⬆ Potvrďte instalaci na obrazovce",
      "appUpdate.pinned": "Pro aktualizaci uvolněte připnutí panelu: dokud je připnutý, Android skrývá obrazovky instalace",
      "appUpdate.preparing": "Počítač aktualizaci ještě připravuje. Klepněte znovu za minutu"
    }
  },
  "ar": {
    "strings": {
      "status.updateTap": "⬆ {version}: اضغط للتحديث",
      "appUpdate.downloading": "⬆ جارٍ جلب التحديث من الكمبيوتر…",
      "appUpdate.permission": "اسمح لـ PhoneBox بتثبيت التطبيقات، ثم اضغط على التحديث مرة أخرى",
      "appUpdate.none": "لا يوجد على الكمبيوتر تطبيق أحدث لإرساله",
      "appUpdate.failed": "تعذّر تحديث التطبيق. حاول مرة أخرى، أو صِل USB للتحديث",
      "appUpdate.confirm": "⬆ أكّد التثبيت على الشاشة",
      "appUpdate.pinned": "ألغِ تثبيت اللوحة للتحديث: يُخفي Android شاشات التثبيت ما دامت مثبّتة",
      "appUpdate.preparing": "لا يزال الكمبيوتر يجهّز التحديث. اضغط مرة أخرى بعد دقيقة"
    }
  },
  "zh-Hant": {
    "strings": {
      "status.updateTap": "⬆ {version}：輕觸即可更新",
      "appUpdate.downloading": "⬆ 正在從電腦取得更新…",
      "appUpdate.permission": "請允許 PhoneBox 安裝應用程式，然後再次輕觸更新",
      "appUpdate.none": "電腦上沒有較新的應用程式可傳送",
      "appUpdate.failed": "應用程式更新失敗。請再試一次，或連接 USB 進行更新",
      "appUpdate.confirm": "⬆ 請在螢幕上確認安裝",
      "appUpdate.pinned": "請取消固定面板後再更新：固定期間 Android 會隱藏安裝畫面",
      "appUpdate.preparing": "電腦仍在準備更新。請一分鐘後再輕觸"
    }
  }
}));
