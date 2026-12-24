import { useEffect, useRef, useState } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

/** Subscribes to every listed line and reports whether updates are arriving live. */
export function useLiveLines(token: string, lineIds: number[], onChange: () => void) {
  const [live, setLive] = useState(false);
  const handler = useRef(onChange);
  useEffect(() => { handler.current = onChange; }, [onChange]);
  const lines = lineIds.join(',');

  useEffect(() => {
    if (!lines) return;
    let open = true;
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/production', { accessTokenFactory: () => token })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.None)
      .build();
    const update = (value: boolean) => { if (open) setLive(value); };
    async function subscribe() {
      await Promise.all(lines.split(',').map(id => connection.invoke('SubscribeToLine', Number(id))));
      update(true);
      handler.current();
    }
    connection.on('OutputChanged', () => handler.current());
    connection.on('WorkOrderStatusChanged', () => handler.current());
    connection.onreconnecting(() => update(false));
    connection.onclose(() => update(false));
    connection.onreconnected(() => void subscribe().catch(() => update(false)));
    void connection.start().then(subscribe).catch(() => update(false));
    return () => {
      open = false;
      setLive(false);
      void connection.stop();
    };
  }, [token, lines]);

  return live;
}
