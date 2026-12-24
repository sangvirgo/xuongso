import { useState, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import {
  App as AntApp, Button, ConfigProvider, Form, Input, Menu, theme,
} from 'antd';
import {
  AppstoreOutlined, BarChartOutlined, ContainerOutlined, LogoutOutlined,
  LineChartOutlined, PlusSquareOutlined, TeamOutlined, UploadOutlined,
} from '@ant-design/icons';
import viVN from 'antd/locale/vi_VN';
import { QueryClient, QueryClientProvider, useMutation } from '@tanstack/react-query';
import { api, json, type Session } from './api';
import { Overview } from './Overview';
import { Dashboard, RecordProduction } from './Production';
import { Inventory } from './Inventory';
import { Payroll } from './Payroll';
import { ExcelImport, Reports } from './Reports';
import { Failure } from './ui';
import 'antd/dist/reset.css';
import '@fontsource-variable/ibm-plex-sans';
import './styles.css';

const sessionKey = 'xuongso.session';
const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: false, staleTime: 15_000, refetchOnWindowFocus: false } },
});

function sessionFromStorage(): Session | null {
  try {
    const value = JSON.parse(sessionStorage.getItem(sessionKey) ?? 'null') as Session | null;
    return value && new Date(value.expiresAt).getTime() > Date.now() ? value : null;
  } catch {
    return null;
  }
}

function Brand() {
  return <div className="brand"><span className="brand-mark" aria-hidden="true"><i /><i /><i /></span>XưởngSố</div>;
}

function Login({ onLogin }: { onLogin: (session: Session) => void }) {
  const login = useMutation({
    mutationFn: (credentials: { username: string; password: string }) =>
      api<Session>('/api/auth/login', undefined, json('POST', credentials)),
    onSuccess: onLogin,
  });
  return <main className="login">
    <div className="login-side">
      <Brand />
      <div className="login-edition">
        <div className="pattern-cut" aria-hidden="true"><span /><span /><span /></div>
        <p>Điều hành<br />xưởng may</p>
      </div>
    </div>
    <section className="login-panel">
      <div className="login-form">
        <h1>Đăng nhập</h1>
        <Form layout="vertical" onFinish={(values) => login.mutate(values)}>
          <Form.Item name="username" label="Tài khoản" rules={[{ required: true, message: 'Nhập tài khoản' }]}>
            <Input autoComplete="username" autoFocus />
          </Form.Item>
          <Form.Item name="password" label="Mật khẩu" rules={[{ required: true, message: 'Nhập mật khẩu' }]}>
            <Input.Password autoComplete="current-password" />
          </Form.Item>
          <Button htmlType="submit" type="primary" block size="large" loading={login.isPending}>Đăng nhập</Button>
        </Form>
        <div className="result"><Failure error={login.error} /></div>
      </div>
    </section>
  </main>;
}

function Workspace({ session, signOut }: { session: Session; signOut: () => void }) {
  const [page, setPage] = useState('');
  const includes = (permission: string) => session.permissions.includes(permission);
  const pages: Array<{ key: string; label: string; icon: ReactNode; content: ReactNode; allowed: boolean }> = [
    { key: 'overview', label: 'Tổng quan', icon: <LineChartOutlined />, content: <Overview session={session} />, allowed: includes('production.read') },
    { key: 'dashboard', label: 'Tiến độ', icon: <AppstoreOutlined />, content: <Dashboard session={session} onRecord={() => setPage('record')} />, allowed: includes('production.read') },
    { key: 'record', label: 'Ghi sản lượng', icon: <PlusSquareOutlined />, content: <RecordProduction session={session} />, allowed: includes('production.write') },
    { key: 'inventory', label: 'Kho vật tư', icon: <ContainerOutlined />, content: <Inventory session={session} />, allowed: includes('inventory.read') },
    { key: 'payroll', label: 'Lương khoán', icon: <TeamOutlined />, content: <Payroll session={session} />,
      allowed: ['payroll.read', 'payroll.approve-output', 'payroll.adjust-output'].some(includes) },
    { key: 'reports', label: 'Báo cáo', icon: <BarChartOutlined />, content: <Reports session={session} />, allowed: includes('production.read') },
    { key: 'import', label: 'Nhập Excel', icon: <UploadOutlined />, content: <ExcelImport session={session} />, allowed: includes('catalog.import') },
  ];
  const available = pages.filter(item => item.allowed);
  const current = available.find(item => item.key === page) ?? available[0];
  return <div className="shell">
    <aside className="sidebar">
      <Brand />
      <nav aria-label="Điều hướng XưởngSố">
        <Menu mode="inline" selectedKeys={current ? [current.key] : []}
          items={available.map(({ key, label, icon }) => ({ key, label, icon }))}
          onClick={({ key }) => setPage(key)} />
      </nav>
    </aside>
    <div className="workspace">
      <header className="topbar">
        <span className="topbar-title"><span>Điều hành xưởng may</span>
          <span aria-hidden="true">/</span><strong>{current?.label ?? 'XưởngSố'}</strong></span>
        <div className="account"><strong>{session.username}</strong>
          <Button type="text" icon={<LogoutOutlined />} onClick={signOut}>Đăng xuất</Button></div>
      </header>
      <main className="content" key={current?.key}>
        {current?.content ?? <p>Tài khoản chưa được cấp quyền sử dụng các chức năng.</p>}
      </main>
    </div>
  </div>;
}

function Root() {
  const [session, setSession] = useState<Session | null>(sessionFromStorage);
  function saveSession(value: Session | null) {
    queryClient.clear();
    if (value) sessionStorage.setItem(sessionKey, JSON.stringify(value));
    else sessionStorage.removeItem(sessionKey);
    setSession(value);
  }
  return <ConfigProvider locale={viVN} virtual={false} theme={{
    algorithm: theme.defaultAlgorithm,
    token: {
      colorPrimary: '#344d7f', colorInfo: '#344d7f', colorText: '#262b32', colorTextSecondary: '#555b67',
      colorBorder: '#d8d9db', colorBgContainer: '#fffefa', borderRadius: 6, controlHeight: 36,
      fontFamily: '"IBM Plex Sans Variable", "Segoe UI", system-ui, sans-serif',
    },
    components: {
      Menu: { itemSelectedBg: '#e4e9f4', itemSelectedColor: '#263c6a', itemBg: 'transparent',
        itemHeight: 40, itemMarginInline: 0 },
      Card: { headerBg: '#fffefa', headerFontSize: 15 },
      Table: { headerBg: '#f1f1ee', headerColor: '#424956', rowHoverBg: '#f1f3f7' },
    },
  }}>
    <AntApp><QueryClientProvider client={queryClient}>
      {session ? <Workspace session={session} signOut={() => saveSession(null)} /> : <Login onLogin={saveSession} />}
    </QueryClientProvider></AntApp>
  </ConfigProvider>;
}

createRoot(document.getElementById('root')!).render(<Root />);
