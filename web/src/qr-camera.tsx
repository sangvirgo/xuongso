import { useEffect, useRef, useState } from 'react';
import { Alert, Button } from 'antd';
import { ScanOutlined } from '@ant-design/icons';

interface QrDetector {
  detect(source: HTMLVideoElement): Promise<Array<{ rawValue: string }>>;
}

type DetectorConstructor = {
  new (options: { formats: string[] }): QrDetector;
  getSupportedFormats(): Promise<string[]>;
};

function detectorConstructor() {
  return (globalThis as typeof globalThis & { BarcodeDetector?: DetectorConstructor }).BarcodeDetector;
}

function CameraPreview({ onScan }: { onScan: (value: string) => void }) {
  const preview = useRef<HTMLVideoElement>(null);
  const [error, setError] = useState('');
  const onScanRef = useRef(onScan);
  useEffect(() => { onScanRef.current = onScan; }, [onScan]);

  useEffect(() => {
    const video = preview.current;
    const Detector = detectorConstructor();
    if (!video || !Detector) return;
    let open = true;
    let stream: MediaStream | undefined;
    let timer: number | undefined;
    const stopCamera = () => stream?.getTracks().forEach(track => track.stop());

    async function begin() {
      const CameraDetector = Detector!;
      if (!(await CameraDetector.getSupportedFormats()).includes('qr_code')) {
        if (open) setError('Trình duyệt không hỗ trợ mã QR qua camera. Bạn có thể nhập mã bó.');
        return;
      }

      const detector = new CameraDetector({ formats: ['qr_code'] });
      stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' } }, audio: false });
      if (!open) {
        stopCamera();
        return;
      }

      const element = video!;
      element.srcObject = stream;
      await element.play();

      async function scan() {
        if (!open) return;
        try {
          const result = element.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA ? await detector.detect(element) : [];
          if (!open) return;
          const code = result.find(item => item.rawValue.trim())?.rawValue.trim();
          if (code) {
            stopCamera();
            onScanRef.current(code);
            return;
          }
          timer = window.setTimeout(() => void scan(), 160);
        } catch {
          stopCamera();
          if (open) setError('Không đọc được camera. Bạn có thể nhập mã bó.');
        }
      }

      void scan();
    }

    void begin().catch(() => {
      stopCamera();
      if (open) setError('Không mở được camera. Kiểm tra quyền camera hoặc nhập mã bó.');
    });

    return () => {
      open = false;
      window.clearTimeout(timer);
      stopCamera();
      video.srcObject = null;
    };
  }, []);

  return <div className="camera-preview">
    {error ? <Alert type="warning" showIcon message={error} />
      : <video ref={preview} muted playsInline aria-label="Camera quét mã QR bó" />}
  </div>;
}

export function QrCamera({ onScan }: { onScan: (value: string) => void }) {
  const [open, setOpen] = useState(false);
  if (!detectorConstructor() || !navigator.mediaDevices?.getUserMedia) return null;
  return <div className="camera-control">
    <Button htmlType="button" icon={<ScanOutlined />} aria-expanded={open} onClick={() => setOpen(!open)}>
      {open ? 'Đóng camera' : 'Quét bằng camera'}
    </Button>
    {open && <CameraPreview onScan={(value) => { setOpen(false); onScan(value); }} />}
  </div>;
}
