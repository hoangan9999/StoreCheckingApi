#!/usr/bin/env python3
"""Doc mot cau tieng Anh thanh tieng, bang model Kokoro chay NGAY TREN MAY NAY.

Vi sao co file nay
------------------
Giong `speechSynthesis` cua may phat am dung nhung doc deu — do that tren may nay thi
Windows chi co ba giong SAPI doi cu (David / Mark / Zira). Gemini TTS thi nghe tu nhien
nhung bac mien phi chi cho **20 doan tieng mot ngay** (10 luot/ngay cho moi model, do
2026-12-04), dung bang mot bai hoc 20 dong. Kokoro chay tai may thi **khong co han muc**.

Do that tren laptop nay: nap model **0,94s** (mot lan, luc khoi dong), moi cau
**~0,7-1,2s**, tuc **2,6-2,9 lan nhanh hon thuc**. Nho vay doc ca bai co the sinh tieng
NGAY TRONG LUC DOC: cau sau sinh xong truoc khi cau truoc ngung, nen khong co khoang im
nao. Day la khac biet lon nhat so voi duong Gemini (~4s/cau, phai tai san ca bai).

⚠️ **Nghe o 127.0.0.1, dung mo ra 0.0.0.0.** Nghe co ve nguoc vi API chay trong Docker,
nhung Docker Desktop tren Windows chuyen tiep `host.docker.internal` bang mot proxy chay
TREN MAY THAT, nen no noi vao loopback duoc — da do that voi Ollama (xem `AiOptions`).
Mo ra 0.0.0.0 chi them cho phoi ra ma khong duoc gi.

⚠️ **Model nap MOT LAN roi giu.** Nap mat ~1 giay; nap lai moi request la tang gap doi
thoi gian cho moi cau, cho mot viec khong can lam lai.

⚠️ **Mot luc chi sinh MOT cau (`LOCK`).** Phien ONNX khong hua la goi song song duoc an
toan, va may nay chi co mot CPU — hai cau cung luc khong nhanh hon, chi them cho de vo.

Chay:
    C:\\Packing\\tts\\Scripts\\python.exe tools\\kokoro-server.py
Cac bien moi truong:
    KOKORO_MODEL   duong dan kokoro-v1.0.onnx   (mac dinh C:\\Packing\\tts\\models\\...)
    KOKORO_VOICES  duong dan voices-v1.0.bin
    KOKORO_HOST    mac dinh 127.0.0.1
    KOKORO_PORT    mac dinh 5055
"""
import io
import json
import os
import sys
import threading
import time
import wave
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

MODEL = os.environ.get('KOKORO_MODEL', r'C:\Packing\tts\models\kokoro-v1.0.onnx')
VOICES = os.environ.get('KOKORO_VOICES', r'C:\Packing\tts\models\voices-v1.0.bin')
HOST = os.environ.get('KOKORO_HOST', '127.0.0.1')
PORT = int(os.environ.get('KOKORO_PORT', '5055'))

# Mot cau, khong phai ca bai. Ke hoach doc ben app von da cat theo cau.
MAX_CHARS = 600

_kokoro = None
_names = []
LOCK = threading.Lock()

# ⚠️ Model co 54 giong, nhung PHAN LON KHONG PHAI TIENG ANH: ef_/em_ Tay Ban Nha, ff_ Phap,
# hf_/hm_ Hindi, if_/im_ Y, jf_/jm_ Nhat, pf_/pm_ Bo Dao Nha, zf_/zm_ Trung. File nay goi
# `create(..., lang='en-us')` nen mot cau tieng Anh doc bang giong Nhat la chu duoc phat am
# theo luat tieng Nhat — DUNG CAI LOI da gap that voi giong Adam (clone giong tieng Viet):
# nghe meo ma khong co gi bao.
#
# Vi vay danh sach giong cua may chu nay CHI CO tieng Anh (af_/am_ My, bf_/bm_ Anh). Loc o
# day chu khong loc o client: phep kiem ten giong trong /speak doc chinh danh sach nay, nen
# mot cai loc duy nhat vua cat bot o cho chon vua tu choi o cho goi.
EN_PREFIX = ('af_', 'am_', 'bf_', 'bm_')


def load():
    """Nap model mot lan. Goi tu luc khoi dong, khong goi trong request."""
    global _kokoro, _names
    from kokoro_onnx import Kokoro
    t0 = time.time()
    _kokoro = Kokoro(MODEL, VOICES)
    have = sorted(_kokoro.get_voices())
    _names = [n for n in have if n.startswith(EN_PREFIX)]
    print('nap model %.2fs | %d giong tieng Anh (model co %d)'
          % (time.time() - t0, len(_names), len(have)), flush=True)


def wav_bytes(samples, rate):
    """Goi PCM float thanh WAV 16-bit — dung dang ma Gemini tra ve, nen client khong doi."""
    import numpy as np
    pcm = (np.clip(samples, -1.0, 1.0) * 32767.0).astype('<i2')
    buf = io.BytesIO()
    with wave.open(buf, 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(pcm.tobytes())
    return buf.getvalue()


class Handler(BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'

    def log_message(self, fmt, *args):
        print('%s %s' % (self.address_string(), fmt % args), flush=True)

    def _json(self, code, obj):
        body = json.dumps(obj, ensure_ascii=False).encode('utf-8')
        self.send_response(code)
        self.send_header('Content-Type', 'application/json; charset=utf-8')
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path.rstrip('/') in ('/health', ''):
            self._json(200, {
                'ok': _kokoro is not None,
                'model': os.path.basename(MODEL),
                'voices': _names,
            })
            return
        self._json(404, {'error': 'khong co duong nay'})

    def do_POST(self):
        if self.path.rstrip('/') != '/speak':
            self._json(404, {'error': 'khong co duong nay'})
            return

        # http.server KHONG doc duoc Transfer-Encoding: chunked — no chi doc Content-Length.
        # Khong noi ra thi than request thanh rong, va loi bao ra la "khong co cau nao de
        # doc": nhin nhu loi cua app chu khong nhu loi truyen tin. Da dinh that mot lan,
        # vi HttpClient cua .NET gui chunked khi dung JsonContent.
        if 'chunked' in (self.headers.get('Transfer-Encoding') or '').lower():
            self._json(400, {'error': 'gui chunked thi may chu nay khong doc duoc than '
                                      'request — dat Content-Length di'})
            return

        try:
            n = int(self.headers.get('Content-Length') or 0)
            body = json.loads(self.rfile.read(n) or b'{}')
        except Exception as e:
            self._json(400, {'error': 'than request khong phai JSON: %s' % e})
            return

        text = str(body.get('text') or '').strip()
        voice = str(body.get('voice') or 'af_heart').strip()
        try:
            speed = float(body.get('speed') or 1.0)
        except (TypeError, ValueError):
            speed = 1.0

        if not text:
            self._json(400, {'error': 'khong co cau nao de doc'})
            return
        if len(text) > MAX_CHARS:
            self._json(400, {'error': 'cau dai qua %d ky tu' % MAX_CHARS})
            return
        # ⚠️ Danh sach giong DONG: ten la thi tu choi, khong lang le doi sang giong mac dinh.
        # Goi sai ten giong la mot cai loi, ma im lang sua ho thi lan sau van goi sai.
        if voice not in _names:
            self._json(400, {'error': 'khong co giong "%s"' % voice})
            return
        # Giu trong khoang Kokoro chiu duoc; ngoai khoang thi tieng meo han.
        speed = max(0.5, min(2.0, speed))

        t0 = time.time()
        try:
            with LOCK:
                samples, rate = _kokoro.create(text, voice=voice, speed=speed, lang='en-us')
        except Exception as e:
            self._json(500, {'error': 'sinh tieng hong: %s' % e})
            return

        data = wav_bytes(samples, rate)
        ms = int((time.time() - t0) * 1000)
        self.send_response(200)
        self.send_header('Content-Type', 'audio/wav')
        self.send_header('Content-Length', str(len(data)))
        self.send_header('X-Tts-Voice', voice)
        self.send_header('X-Tts-Ms', str(ms))
        self.end_headers()
        self.wfile.write(data)


def main():
    load()
    srv = ThreadingHTTPServer((HOST, PORT), Handler)
    print('nghe o http://%s:%d — POST /speak, GET /health' % (HOST, PORT), flush=True)
    try:
        srv.serve_forever()
    except KeyboardInterrupt:
        print('dung', flush=True)
    return 0


if __name__ == '__main__':
    sys.exit(main())
