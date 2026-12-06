'use strict';
// PhoneBox interface translations for the Spotify library widget and its note in Settings › Control Deck (#1283).
// Loads after locale-zz-night.js and uses its deep merge (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "w.spl.playlists": "Playlists",
      "w.spl.liked": "Liked songs",
      "w.spl.back": "Back",
      "w.spl.playAll": "Play playlist",
      "w.spl.more": "Load more",
      "w.spl.empty": "Nothing here",
      "w.spl.noWidget": "Add a Spotify library widget to an enabled page",
      "w.spl.reconnect": "Reconnect Spotify in desktop settings to allow playlists",
      "w.spl.notOwn": "Spotify lists the tracks only of playlists you own or collaborate on. You can still play it.",
      "w.spl.gone": "That item is no longer available; refresh the list",
      "s.cd.spotifyLibraryReconnect": "The Spotify library widget needs to read your playlists and liked songs. Press Connect Spotify once more to allow it."
    }
  },
  "tr": {
    "strings": {
      "w.spl.playlists": "Çalma listeleri",
      "w.spl.liked": "Beğenilen şarkılar",
      "w.spl.back": "Geri",
      "w.spl.playAll": "Çalma listesini çal",
      "w.spl.more": "Daha fazla yükle",
      "w.spl.empty": "Burada bir şey yok",
      "w.spl.noWidget": "Etkin bir sayfaya Spotify kitaplığı widget'ı ekleyin",
      "w.spl.reconnect": "Çalma listelerine izin vermek için Spotify'ı masaüstü ayarlarından yeniden bağlayın",
      "w.spl.notOwn": "Spotify yalnızca sahibi olduğunuz ya da ortak çalıştığınız çalma listelerinin şarkılarını listeler. Yine de çalabilirsiniz.",
      "w.spl.gone": "Bu öğe artık yok; listeyi yenileyin",
      "s.cd.spotifyLibraryReconnect": "Spotify kitaplığı widget'ının çalma listelerinizi ve beğenilen şarkılarınızı okuması gerekiyor. İzin vermek için Spotify'ı bağla'ya bir kez daha basın."
    },
    "catalog": {
      "Spotify library": "Spotify kitaplığı",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Spotify çalma listeleriniz ve beğenilen şarkılarınız; bir şarkıya dokunun, kendi çalma listesinin içinde çalsın. Ekledikten sonra Spotify'ı bir kez yeniden bağlayın."
    },
    "panel": {
      "Spotify library": "Spotify kitaplığı"
    }
  },
  "de": {
    "strings": {
      "w.spl.playlists": "Playlists",
      "w.spl.liked": "Lieblingssongs",
      "w.spl.back": "Zurück",
      "w.spl.playAll": "Playlist abspielen",
      "w.spl.more": "Mehr laden",
      "w.spl.empty": "Nichts hier",
      "w.spl.noWidget": "Spotify-Bibliothek-Widget zu einer aktiven Seite hinzufügen",
      "w.spl.reconnect": "Spotify in den Desktop-Einstellungen neu verbinden, um Playlists zu erlauben",
      "w.spl.notOwn": "Spotify listet die Titel nur von Playlists, die dir gehören oder an denen du mitarbeitest. Abspielen geht trotzdem.",
      "w.spl.gone": "Dieser Eintrag ist nicht mehr verfügbar; Liste neu laden",
      "s.cd.spotifyLibraryReconnect": "Das Widget Spotify-Bibliothek muss deine Playlists und Lieblingssongs lesen. Drücke noch einmal auf Spotify verbinden, um es zu erlauben."
    },
    "catalog": {
      "Spotify library": "Spotify-Bibliothek",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Deine Spotify-Playlists und Lieblingssongs; tippe auf einen Titel, um ihn in seiner Playlist abzuspielen. Verbinde Spotify nach dem Hinzufügen einmal neu."
    },
    "panel": {
      "Spotify library": "Spotify-Bibliothek"
    }
  },
  "fr": {
    "strings": {
      "w.spl.playlists": "Playlists",
      "w.spl.liked": "Titres likés",
      "w.spl.back": "Retour",
      "w.spl.playAll": "Lire la playlist",
      "w.spl.more": "Charger plus",
      "w.spl.empty": "Rien ici",
      "w.spl.noWidget": "Ajoutez un widget Bibliothèque Spotify à une page activée",
      "w.spl.reconnect": "Reconnectez Spotify dans les paramètres du bureau pour autoriser les playlists",
      "w.spl.notOwn": "Spotify ne liste les titres que des playlists qui vous appartiennent ou auxquelles vous collaborez. Vous pouvez quand même la lire.",
      "w.spl.gone": "Cet élément n'est plus disponible ; actualisez la liste",
      "s.cd.spotifyLibraryReconnect": "Le widget Bibliothèque Spotify doit lire vos playlists et vos titres likés. Appuyez encore une fois sur Connecter Spotify pour l'autoriser."
    },
    "catalog": {
      "Spotify library": "Bibliothèque Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Vos playlists et titres likés Spotify ; touchez un titre pour le lire dans sa playlist. Reconnectez Spotify une fois après l'ajout."
    },
    "panel": {
      "Spotify library": "Bibliothèque Spotify"
    }
  },
  "es": {
    "strings": {
      "w.spl.playlists": "Listas",
      "w.spl.liked": "Canciones que te gustan",
      "w.spl.back": "Atrás",
      "w.spl.playAll": "Reproducir lista",
      "w.spl.more": "Cargar más",
      "w.spl.empty": "No hay nada",
      "w.spl.noWidget": "Añade un widget Biblioteca de Spotify a una página activada",
      "w.spl.reconnect": "Vuelve a conectar Spotify en los ajustes del ordenador para permitir las listas",
      "w.spl.notOwn": "Spotify solo muestra las canciones de las listas que son tuyas o en las que colaboras. Aun así puedes reproducirla.",
      "w.spl.gone": "Ese elemento ya no está disponible; actualiza la lista",
      "s.cd.spotifyLibraryReconnect": "El widget Biblioteca de Spotify necesita leer tus listas y tus canciones que te gustan. Pulsa Conectar Spotify una vez más para permitirlo."
    },
    "catalog": {
      "Spotify library": "Biblioteca de Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Tus listas y canciones que te gustan de Spotify; toca una canción para reproducirla dentro de su lista. Vuelve a conectar Spotify una vez después de añadirlo."
    },
    "panel": {
      "Spotify library": "Biblioteca de Spotify"
    }
  },
  "it": {
    "strings": {
      "w.spl.playlists": "Playlist",
      "w.spl.liked": "Brani che ti piacciono",
      "w.spl.back": "Indietro",
      "w.spl.playAll": "Riproduci playlist",
      "w.spl.more": "Carica altri",
      "w.spl.empty": "Niente qui",
      "w.spl.noWidget": "Aggiungi un widget Libreria Spotify a una pagina attiva",
      "w.spl.reconnect": "Ricollega Spotify nelle impostazioni del computer per consentire le playlist",
      "w.spl.notOwn": "Spotify elenca i brani solo delle playlist tue o a cui collabori. Puoi comunque riprodurla.",
      "w.spl.gone": "Questo elemento non è più disponibile; aggiorna l'elenco",
      "s.cd.spotifyLibraryReconnect": "Il widget Libreria Spotify deve leggere le tue playlist e i brani che ti piacciono. Premi ancora una volta Collega Spotify per consentirlo."
    },
    "catalog": {
      "Spotify library": "Libreria Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Le tue playlist e i brani che ti piacciono su Spotify; tocca un brano per riprodurlo nella sua playlist. Ricollega Spotify una volta dopo averlo aggiunto."
    },
    "panel": {
      "Spotify library": "Libreria Spotify"
    }
  },
  "pt": {
    "strings": {
      "w.spl.playlists": "Playlists",
      "w.spl.liked": "Músicas favoritas",
      "w.spl.back": "Voltar",
      "w.spl.playAll": "Reproduzir playlist",
      "w.spl.more": "Carregar mais",
      "w.spl.empty": "Nada aqui",
      "w.spl.noWidget": "Adicione um widget Biblioteca do Spotify a uma página ativada",
      "w.spl.reconnect": "Volte a ligar o Spotify nas definições do computador para permitir playlists",
      "w.spl.notOwn": "O Spotify só lista as faixas das playlists que são suas ou em que colabora. Pode reproduzi-la na mesma.",
      "w.spl.gone": "Esse item já não está disponível; atualize a lista",
      "s.cd.spotifyLibraryReconnect": "O widget Biblioteca do Spotify precisa de ler as suas playlists e músicas favoritas. Prima Ligar ao Spotify mais uma vez para o permitir."
    },
    "catalog": {
      "Spotify library": "Biblioteca do Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "As suas playlists e músicas favoritas do Spotify; toque numa faixa para a reproduzir dentro da playlist. Volte a ligar o Spotify uma vez depois de o adicionar."
    },
    "panel": {
      "Spotify library": "Biblioteca do Spotify"
    }
  },
  "pt-BR": {
    "strings": {
      "w.spl.playlists": "Playlists",
      "w.spl.liked": "Músicas curtidas",
      "w.spl.back": "Voltar",
      "w.spl.playAll": "Tocar playlist",
      "w.spl.more": "Carregar mais",
      "w.spl.empty": "Nada aqui",
      "w.spl.noWidget": "Adicione um widget Biblioteca do Spotify a uma página ativada",
      "w.spl.reconnect": "Reconecte o Spotify nas configurações do computador para permitir playlists",
      "w.spl.notOwn": "O Spotify só lista as faixas de playlists que são suas ou em que você colabora. Você ainda pode tocá-la.",
      "w.spl.gone": "Esse item não está mais disponível; atualize a lista",
      "s.cd.spotifyLibraryReconnect": "O widget Biblioteca do Spotify precisa ler suas playlists e músicas curtidas. Clique em Conectar ao Spotify mais uma vez para permitir."
    },
    "catalog": {
      "Spotify library": "Biblioteca do Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Suas playlists e músicas curtidas do Spotify; toque numa faixa para tocá-la dentro da playlist. Reconecte o Spotify uma vez depois de adicioná-lo."
    },
    "panel": {
      "Spotify library": "Biblioteca do Spotify"
    }
  },
  "ro": {
    "strings": {
      "w.spl.playlists": "Playlisturi",
      "w.spl.liked": "Melodii apreciate",
      "w.spl.back": "Înapoi",
      "w.spl.playAll": "Redă playlistul",
      "w.spl.more": "Încarcă mai multe",
      "w.spl.empty": "Nimic aici",
      "w.spl.noWidget": "Adaugă un widget Bibliotecă Spotify pe o pagină activată",
      "w.spl.reconnect": "Reconectează Spotify în setările de pe computer pentru a permite playlisturile",
      "w.spl.notOwn": "Spotify listează melodiile doar din playlisturile tale sau la care colaborezi. Îl poți reda totuși.",
      "w.spl.gone": "Elementul nu mai este disponibil; reîmprospătează lista",
      "s.cd.spotifyLibraryReconnect": "Widgetul Bibliotecă Spotify trebuie să citească playlisturile și melodiile tale apreciate. Apasă încă o dată Conectează Spotify pentru a permite."
    },
    "catalog": {
      "Spotify library": "Bibliotecă Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Playlisturile și melodiile tale apreciate din Spotify; atinge o melodie ca să o redai în playlistul ei. Reconectează Spotify o dată după ce îl adaugi."
    },
    "panel": {
      "Spotify library": "Bibliotecă Spotify"
    }
  },
  "nl": {
    "strings": {
      "w.spl.playlists": "Afspeellijsten",
      "w.spl.liked": "Gelikete nummers",
      "w.spl.back": "Terug",
      "w.spl.playAll": "Afspeellijst afspelen",
      "w.spl.more": "Meer laden",
      "w.spl.empty": "Niets hier",
      "w.spl.noWidget": "Voeg een Spotify-bibliotheekwidget toe aan een ingeschakelde pagina",
      "w.spl.reconnect": "Verbind Spotify opnieuw in de computerinstellingen om afspeellijsten toe te staan",
      "w.spl.notOwn": "Spotify toont alleen de nummers van afspeellijsten die van jou zijn of waaraan je meewerkt. Afspelen kan nog wel.",
      "w.spl.gone": "Dit item is niet meer beschikbaar; vernieuw de lijst",
      "s.cd.spotifyLibraryReconnect": "De widget Spotify-bibliotheek moet je afspeellijsten en gelikete nummers lezen. Druk nog een keer op Spotify verbinden om dat toe te staan."
    },
    "catalog": {
      "Spotify library": "Spotify-bibliotheek",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Je Spotify-afspeellijsten en gelikete nummers; tik op een nummer om het in zijn afspeellijst af te spelen. Verbind Spotify na het toevoegen één keer opnieuw."
    },
    "panel": {
      "Spotify library": "Spotify-bibliotheek"
    }
  },
  "pl": {
    "strings": {
      "w.spl.playlists": "Playlisty",
      "w.spl.liked": "Polubione utwory",
      "w.spl.back": "Wstecz",
      "w.spl.playAll": "Odtwórz playlistę",
      "w.spl.more": "Wczytaj więcej",
      "w.spl.empty": "Nic tu nie ma",
      "w.spl.noWidget": "Dodaj widżet Biblioteka Spotify do włączonej strony",
      "w.spl.reconnect": "Połącz ponownie Spotify w ustawieniach komputera, aby zezwolić na playlisty",
      "w.spl.notOwn": "Spotify pokazuje utwory tylko z playlist, których jesteś właścicielem lub współtwórcą. Nadal możesz ją odtworzyć.",
      "w.spl.gone": "Ten element nie jest już dostępny; odśwież listę",
      "s.cd.spotifyLibraryReconnect": "Widżet Biblioteka Spotify musi odczytać Twoje playlisty i polubione utwory. Naciśnij jeszcze raz Połącz ze Spotify, aby na to zezwolić."
    },
    "catalog": {
      "Spotify library": "Biblioteka Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Twoje playlisty i polubione utwory ze Spotify; dotknij utworu, aby odtworzyć go w jego playliście. Po dodaniu połącz Spotify ponownie jeden raz."
    },
    "panel": {
      "Spotify library": "Biblioteka Spotify"
    }
  },
  "ru": {
    "strings": {
      "w.spl.playlists": "Плейлисты",
      "w.spl.liked": "Любимые треки",
      "w.spl.back": "Назад",
      "w.spl.playAll": "Воспроизвести плейлист",
      "w.spl.more": "Загрузить ещё",
      "w.spl.empty": "Здесь пусто",
      "w.spl.noWidget": "Добавьте виджет «Библиотека Spotify» на включённую страницу",
      "w.spl.reconnect": "Переподключите Spotify в настройках компьютера, чтобы разрешить плейлисты",
      "w.spl.notOwn": "Spotify показывает треки только тех плейлистов, которые принадлежат вам или где вы соавтор. Включить его всё равно можно.",
      "w.spl.gone": "Этот элемент больше недоступен; обновите список",
      "s.cd.spotifyLibraryReconnect": "Виджету «Библиотека Spotify» нужно читать ваши плейлисты и любимые треки. Нажмите «Подключить Spotify» ещё раз, чтобы разрешить."
    },
    "catalog": {
      "Spotify library": "Библиотека Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Ваши плейлисты и любимые треки Spotify; нажмите на трек, чтобы включить его внутри плейлиста. После добавления переподключите Spotify один раз."
    },
    "panel": {
      "Spotify library": "Библиотека Spotify"
    }
  },
  "el": {
    "strings": {
      "w.spl.playlists": "Λίστες",
      "w.spl.liked": "Αγαπημένα τραγούδια",
      "w.spl.back": "Πίσω",
      "w.spl.playAll": "Αναπαραγωγή λίστας",
      "w.spl.more": "Φόρτωση περισσότερων",
      "w.spl.empty": "Δεν υπάρχει τίποτα",
      "w.spl.noWidget": "Πρόσθεσε ένα γραφικό στοιχείο Βιβλιοθήκη Spotify σε ενεργή σελίδα",
      "w.spl.reconnect": "Σύνδεσε ξανά το Spotify στις ρυθμίσεις του υπολογιστή για να επιτρέψεις τις λίστες",
      "w.spl.notOwn": "Το Spotify δείχνει τα τραγούδια μόνο από λίστες που σου ανήκουν ή στις οποίες συνεργάζεσαι. Μπορείς όμως να την παίξεις.",
      "w.spl.gone": "Αυτό το στοιχείο δεν είναι πια διαθέσιμο· ανανέωσε τη λίστα",
      "s.cd.spotifyLibraryReconnect": "Η Βιβλιοθήκη Spotify χρειάζεται να διαβάσει τις λίστες και τα αγαπημένα σου τραγούδια. Πάτησε ξανά Σύνδεση Spotify για να το επιτρέψεις."
    },
    "catalog": {
      "Spotify library": "Βιβλιοθήκη Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Οι λίστες και τα αγαπημένα σου τραγούδια στο Spotify· πάτησε ένα τραγούδι για να παίξει μέσα στη λίστα του. Σύνδεσε ξανά το Spotify μία φορά αφού το προσθέσεις."
    },
    "panel": {
      "Spotify library": "Βιβλιοθήκη Spotify"
    }
  },
  "vi": {
    "strings": {
      "w.spl.playlists": "Danh sách phát",
      "w.spl.liked": "Bài hát đã thích",
      "w.spl.back": "Quay lại",
      "w.spl.playAll": "Phát danh sách",
      "w.spl.more": "Tải thêm",
      "w.spl.empty": "Không có gì",
      "w.spl.noWidget": "Hãy thêm tiện ích Thư viện Spotify vào một trang đang bật",
      "w.spl.reconnect": "Kết nối lại Spotify trong cài đặt máy tính để cho phép danh sách phát",
      "w.spl.notOwn": "Spotify chỉ liệt kê bài hát của danh sách phát do bạn sở hữu hoặc cộng tác. Bạn vẫn có thể phát nó.",
      "w.spl.gone": "Mục này không còn nữa; hãy làm mới danh sách",
      "s.cd.spotifyLibraryReconnect": "Tiện ích Thư viện Spotify cần đọc danh sách phát và bài hát đã thích của bạn. Nhấn Kết nối Spotify thêm một lần để cho phép."
    },
    "catalog": {
      "Spotify library": "Thư viện Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Danh sách phát và bài hát đã thích trên Spotify; chạm vào một bài để phát trong danh sách của nó. Kết nối lại Spotify một lần sau khi thêm."
    },
    "panel": {
      "Spotify library": "Thư viện Spotify"
    }
  },
  "zh": {
    "strings": {
      "w.spl.playlists": "歌单",
      "w.spl.liked": "已点赞的歌曲",
      "w.spl.back": "返回",
      "w.spl.playAll": "播放歌单",
      "w.spl.more": "加载更多",
      "w.spl.empty": "这里什么都没有",
      "w.spl.noWidget": "请将 Spotify 音乐库小组件添加到已启用的页面",
      "w.spl.reconnect": "请在电脑设置中重新连接 Spotify 以允许读取歌单",
      "w.spl.notOwn": "Spotify 只列出你拥有或参与协作的歌单中的歌曲。仍然可以播放整个歌单。",
      "w.spl.gone": "该项目已不可用；请刷新列表",
      "s.cd.spotifyLibraryReconnect": "Spotify 音乐库小组件需要读取你的歌单和已点赞的歌曲。请再按一次“连接 Spotify”以允许。"
    },
    "catalog": {
      "Spotify library": "Spotify 音乐库",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "你的 Spotify 歌单和已点赞的歌曲；点按一首歌即可在其歌单中播放。添加后请重新连接一次 Spotify。"
    },
    "panel": {
      "Spotify library": "Spotify 音乐库"
    }
  },
  "zh-Hant": {
    "strings": {
      "w.spl.playlists": "播放清單",
      "w.spl.liked": "已按讚的歌曲",
      "w.spl.back": "返回",
      "w.spl.playAll": "播放播放清單",
      "w.spl.more": "載入更多",
      "w.spl.empty": "這裡什麼都沒有",
      "w.spl.noWidget": "請將 Spotify 音樂庫小工具新增到已啟用的頁面",
      "w.spl.reconnect": "請在電腦設定中重新連結 Spotify 以允許讀取播放清單",
      "w.spl.notOwn": "Spotify 只列出你擁有或參與協作的播放清單中的歌曲。仍然可以播放整個清單。",
      "w.spl.gone": "此項目已無法使用；請重新整理清單",
      "s.cd.spotifyLibraryReconnect": "Spotify 音樂庫小工具需要讀取你的播放清單和已按讚的歌曲。請再按一次「連結 Spotify」以允許。"
    },
    "catalog": {
      "Spotify library": "Spotify 音樂庫",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "你的 Spotify 播放清單和已按讚的歌曲；點一下歌曲即可在其播放清單中播放。新增後請重新連結一次 Spotify。"
    },
    "panel": {
      "Spotify library": "Spotify 音樂庫"
    }
  },
  "ja": {
    "strings": {
      "w.spl.playlists": "プレイリスト",
      "w.spl.liked": "お気に入りの曲",
      "w.spl.back": "戻る",
      "w.spl.playAll": "プレイリストを再生",
      "w.spl.more": "さらに読み込む",
      "w.spl.empty": "何もありません",
      "w.spl.noWidget": "有効なページに Spotify ライブラリウィジェットを追加してください",
      "w.spl.reconnect": "プレイリストを許可するには、PC の設定で Spotify を再接続してください",
      "w.spl.notOwn": "Spotify は、自分が所有または共同編集しているプレイリストの曲だけを一覧表示します。再生はできます。",
      "w.spl.gone": "この項目はもう利用できません。リストを更新してください",
      "s.cd.spotifyLibraryReconnect": "Spotify ライブラリウィジェットはプレイリストとお気に入りの曲を読み取る必要があります。許可するには「Spotify に接続」をもう一度押してください。"
    },
    "catalog": {
      "Spotify library": "Spotify ライブラリ",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Spotify のプレイリストとお気に入りの曲。曲をタップすると、そのプレイリストの中で再生します。追加後に Spotify を一度再接続してください。"
    },
    "panel": {
      "Spotify library": "Spotify ライブラリ"
    }
  },
  "ko": {
    "strings": {
      "w.spl.playlists": "플레이리스트",
      "w.spl.liked": "좋아요 표시한 곡",
      "w.spl.back": "뒤로",
      "w.spl.playAll": "플레이리스트 재생",
      "w.spl.more": "더 불러오기",
      "w.spl.empty": "항목 없음",
      "w.spl.noWidget": "활성화된 페이지에 Spotify 보관함 위젯을 추가하세요",
      "w.spl.reconnect": "플레이리스트를 허용하려면 PC 설정에서 Spotify를 다시 연결하세요",
      "w.spl.notOwn": "Spotify는 내가 소유하거나 공동 작업하는 플레이리스트의 곡만 보여 줍니다. 재생은 할 수 있습니다.",
      "w.spl.gone": "이 항목은 더 이상 사용할 수 없습니다. 목록을 새로 고치세요",
      "s.cd.spotifyLibraryReconnect": "Spotify 보관함 위젯이 플레이리스트와 좋아요 표시한 곡을 읽어야 합니다. 허용하려면 Spotify 연결을 한 번 더 누르세요."
    },
    "catalog": {
      "Spotify library": "Spotify 보관함",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Spotify 플레이리스트와 좋아요 표시한 곡. 곡을 탭하면 해당 플레이리스트 안에서 재생합니다. 추가한 뒤 Spotify를 한 번 다시 연결하세요."
    },
    "panel": {
      "Spotify library": "Spotify 보관함"
    }
  },
  "id": {
    "strings": {
      "w.spl.playlists": "Daftar putar",
      "w.spl.liked": "Lagu yang disukai",
      "w.spl.back": "Kembali",
      "w.spl.playAll": "Putar daftar putar",
      "w.spl.more": "Muat lagi",
      "w.spl.empty": "Tidak ada apa-apa",
      "w.spl.noWidget": "Tambahkan widget Pustaka Spotify ke halaman yang aktif",
      "w.spl.reconnect": "Hubungkan ulang Spotify di pengaturan komputer untuk mengizinkan daftar putar",
      "w.spl.notOwn": "Spotify hanya menampilkan lagu dari daftar putar milik Anda atau yang Anda ikut kelola. Anda tetap bisa memutarnya.",
      "w.spl.gone": "Item itu sudah tidak tersedia; segarkan daftarnya",
      "s.cd.spotifyLibraryReconnect": "Widget Pustaka Spotify perlu membaca daftar putar dan lagu yang Anda sukai. Tekan Hubungkan Spotify sekali lagi untuk mengizinkannya."
    },
    "catalog": {
      "Spotify library": "Pustaka Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Daftar putar dan lagu yang Anda sukai di Spotify; ketuk lagu untuk memutarnya di dalam daftar putarnya. Hubungkan ulang Spotify sekali setelah menambahkannya."
    },
    "panel": {
      "Spotify library": "Pustaka Spotify"
    }
  },
  "th": {
    "strings": {
      "w.spl.playlists": "เพลย์ลิสต์",
      "w.spl.liked": "เพลงที่ชอบ",
      "w.spl.back": "กลับ",
      "w.spl.playAll": "เล่นเพลย์ลิสต์",
      "w.spl.more": "โหลดเพิ่ม",
      "w.spl.empty": "ไม่มีรายการ",
      "w.spl.noWidget": "เพิ่มวิดเจ็ตคลังเพลง Spotify ในหน้าที่เปิดใช้งาน",
      "w.spl.reconnect": "เชื่อมต่อ Spotify ใหม่ในการตั้งค่าบนคอมพิวเตอร์เพื่ออนุญาตเพลย์ลิสต์",
      "w.spl.notOwn": "Spotify แสดงเพลงเฉพาะในเพลย์ลิสต์ที่คุณเป็นเจ้าของหรือร่วมแก้ไข แต่ยังเล่นเพลย์ลิสต์นี้ได้",
      "w.spl.gone": "รายการนี้ไม่มีแล้ว โปรดรีเฟรชรายการ",
      "s.cd.spotifyLibraryReconnect": "วิดเจ็ตคลังเพลง Spotify ต้องอ่านเพลย์ลิสต์และเพลงที่คุณชอบ กดเชื่อมต่อ Spotify อีกครั้งเพื่ออนุญาต"
    },
    "catalog": {
      "Spotify library": "คลังเพลง Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "เพลย์ลิสต์และเพลงที่ชอบใน Spotify แตะเพลงเพื่อเล่นภายในเพลย์ลิสต์ของมัน หลังเพิ่มแล้วให้เชื่อมต่อ Spotify ใหม่หนึ่งครั้ง"
    },
    "panel": {
      "Spotify library": "คลังเพลง Spotify"
    }
  },
  "uk": {
    "strings": {
      "w.spl.playlists": "Плейлисти",
      "w.spl.liked": "Улюблені треки",
      "w.spl.back": "Назад",
      "w.spl.playAll": "Відтворити плейлист",
      "w.spl.more": "Завантажити ще",
      "w.spl.empty": "Тут порожньо",
      "w.spl.noWidget": "Додайте віджет «Бібліотека Spotify» на увімкнену сторінку",
      "w.spl.reconnect": "Перепідключіть Spotify у налаштуваннях комп'ютера, щоб дозволити плейлисти",
      "w.spl.notOwn": "Spotify показує треки лише тих плейлистів, які належать вам або де ви співавтор. Увімкнути його все одно можна.",
      "w.spl.gone": "Цей елемент більше недоступний; оновіть список",
      "s.cd.spotifyLibraryReconnect": "Віджету «Бібліотека Spotify» потрібно читати ваші плейлисти й улюблені треки. Натисніть «Підключити Spotify» ще раз, щоб дозволити."
    },
    "catalog": {
      "Spotify library": "Бібліотека Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Ваші плейлисти й улюблені треки Spotify; торкніться треку, щоб увімкнути його в межах плейлиста. Після додавання перепідключіть Spotify один раз."
    },
    "panel": {
      "Spotify library": "Бібліотека Spotify"
    }
  },
  "hi": {
    "strings": {
      "w.spl.playlists": "प्लेलिस्ट",
      "w.spl.liked": "पसंद किए गए गाने",
      "w.spl.back": "वापस",
      "w.spl.playAll": "प्लेलिस्ट चलाएँ",
      "w.spl.more": "और लोड करें",
      "w.spl.empty": "यहाँ कुछ नहीं है",
      "w.spl.noWidget": "किसी सक्षम पेज पर Spotify लाइब्रेरी विजेट जोड़ें",
      "w.spl.reconnect": "प्लेलिस्ट की अनुमति देने के लिए कंप्यूटर सेटिंग्स में Spotify को फिर से कनेक्ट करें",
      "w.spl.notOwn": "Spotify सिर्फ़ उन्हीं प्लेलिस्ट के गाने दिखाता है जो आपकी हैं या जिनमें आप सहयोगी हैं। फिर भी इसे चला सकते हैं।",
      "w.spl.gone": "यह आइटम अब उपलब्ध नहीं है; सूची रीफ़्रेश करें",
      "s.cd.spotifyLibraryReconnect": "Spotify लाइब्रेरी विजेट को आपकी प्लेलिस्ट और पसंद किए गए गाने पढ़ने होंगे। अनुमति देने के लिए Spotify कनेक्ट करें एक बार और दबाएँ।"
    },
    "catalog": {
      "Spotify library": "Spotify लाइब्रेरी",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "आपकी Spotify प्लेलिस्ट और पसंद किए गए गाने; किसी गाने पर टैप करें ताकि वह अपनी प्लेलिस्ट में चले। जोड़ने के बाद Spotify को एक बार फिर से कनेक्ट करें।"
    },
    "panel": {
      "Spotify library": "Spotify लाइब्रेरी"
    }
  },
  "cs": {
    "strings": {
      "w.spl.playlists": "Playlisty",
      "w.spl.liked": "Oblíbené skladby",
      "w.spl.back": "Zpět",
      "w.spl.playAll": "Přehrát playlist",
      "w.spl.more": "Načíst další",
      "w.spl.empty": "Nic tu není",
      "w.spl.noWidget": "Přidejte widget Knihovna Spotify na povolenou stránku",
      "w.spl.reconnect": "Znovu připojte Spotify v nastavení počítače, abyste povolili playlisty",
      "w.spl.notOwn": "Spotify vypisuje skladby jen z playlistů, které vlastníte nebo na kterých spolupracujete. Přehrát ho přesto můžete.",
      "w.spl.gone": "Tato položka už není dostupná; obnovte seznam",
      "s.cd.spotifyLibraryReconnect": "Widget Knihovna Spotify potřebuje číst vaše playlisty a oblíbené skladby. Povolte to dalším stisknutím Připojit Spotify."
    },
    "catalog": {
      "Spotify library": "Knihovna Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "Vaše playlisty a oblíbené skladby ze Spotify; klepnutím na skladbu ji přehrajete v jejím playlistu. Po přidání jednou znovu připojte Spotify."
    },
    "panel": {
      "Spotify library": "Knihovna Spotify"
    }
  },
  "ar": {
    "strings": {
      "w.spl.playlists": "قوائم التشغيل",
      "w.spl.liked": "الأغاني التي أعجبتك",
      "w.spl.back": "رجوع",
      "w.spl.playAll": "تشغيل القائمة",
      "w.spl.more": "تحميل المزيد",
      "w.spl.empty": "لا يوجد شيء",
      "w.spl.noWidget": "أضف أداة مكتبة Spotify إلى صفحة مفعّلة",
      "w.spl.reconnect": "أعد ربط Spotify من إعدادات الحاسوب للسماح بقوائم التشغيل",
      "w.spl.notOwn": "يعرض Spotify أغاني القوائم التي تملكها أو تشارك فيها فقط. لا يزال بإمكانك تشغيلها.",
      "w.spl.gone": "لم يعد هذا العنصر متاحًا؛ حدّث القائمة",
      "s.cd.spotifyLibraryReconnect": "تحتاج أداة مكتبة Spotify إلى قراءة قوائم التشغيل والأغاني التي أعجبتك. اضغط ربط Spotify مرة أخرى للسماح بذلك."
    },
    "catalog": {
      "Spotify library": "مكتبة Spotify",
      "Your Spotify playlists and liked songs; tap a track to play it inside its playlist. Reconnect Spotify once after adding it.": "قوائم تشغيل Spotify والأغاني التي أعجبتك؛ اضغط على أغنية لتشغيلها داخل قائمتها. أعد ربط Spotify مرة واحدة بعد إضافتها."
    },
    "panel": {
      "Spotify library": "مكتبة Spotify"
    }
  }
}));
