import { useState, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import {
  App as AntApp, Button, ConfigProvider, Form, Input, Layout, Menu, theme,
} from 'antd';
import {
  AppstoreOutlined, BarChartOutlined, ContainerOutlined, LogoutOutlined,
  PlusSquareOutlined, TeamOutlined, UploadOutlined,
} from '@ant-design/icons';
import { QueryClient, QueryClientProvider, useMutation } from '@tanstack/react-query';
import { api, json, type Session } from './api';
import { Dashboard, RecordProduction } from './Production';
import { Inventory } from './Inventory';
import { Payroll } from './Payroll';
import { ExcelImport, Reports } from './Reports';
import { Failure } from './ui';
import 'antd/dist/reset.css';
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

function Login({ onLogin }: { onLogin: (session: Session) => void }) {
  const login = useMutation({
    mutationFn: (credentials: { username: string; password: string }) =>
      api<Session>('/api/auth/login', undefined, json('POST', credentials)),
    onSuccess: onLogin,
  });
  return <main className="login">
    <div className="login-side">
      <div className="brand"><span className="brand-mark"><AppstoreOutlined /></span>XưởngSố</div>
      <div className="login-visual" aria-hidden="true"><span /><span /><span /><span /><i /><i /><i /></div>
      <p>Điều hành sản xuất xưởng may</p>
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
    { key: 'dashboard', label: 'Tiến độ', icon: <AppstoreOutlined />, content: <Dashboard session={session} />, allowed: includes('production.read') },
    { key: 'record', label: 'Ghi sản lượng', icon: <PlusSquareOutlined />, content: <RecordProduction session={session} />, allowed: includes('production.write') },
    { key: 'inventory', label: 'Kho vật tư', icon: <ContainerOutlined />, content: <Inventory session={session} />, allowed: includes('inventory.read') },
    { key: 'payroll', label: 'Lương khoán', icon: <TeamOutlined />, content: <Payroll session={session} />,
      allowed: ['payroll.read', 'payroll.approve-output', 'payroll.adjust-output'].some(includes) },
    { key: 'reports', label: 'Báo cáo', icon: <BarChartOutlined />, content: <Reports session={session} />, allowed: includes('production.read') },
    { key: 'import', label: 'Nhập Excel', icon: <UploadOutlined />, content: <ExcelImport session={session} />, allowed: includes('catalog.import') },
  ];
  const available = pages.filter(item => item.allowed);
  const current = available.find(item => item.key === page) ?? available[0];
  return <Layout className="shell">
    <Layout.Sider className="sidebar" width={226} breakpoint="md" collapsedWidth={0} theme="dark">
      <div className="brand"><span className="brand-mark"><AppstoreOutlined /></span>XưởngSố</div>
      <Menu theme="dark" mode="inline" selectedKeys={current ? [current.key] : []}
        items={available.map(({ key, label, icon }) => ({ key, label, icon }))}
        onClick={({ key }) => setPage(key)} />
    </Layout.Sider>
    <Layout className="workspace">
      <Layout.Header className="topbar">
        <span className="topbar-title">{current?.label ?? 'XưởngSố'}</span>
        <div className="account"><strong>{session.username}</strong>
          <Button type="text" icon={<LogoutOutlined />} onClick={signOut}>Đăng xuất</Button></div>
      </Layout.Header>
      <Layout.Content className="content" key={current?.key}>
        {current?.content ?? <p>Tài khoản chưa được cấp quyền sử dụng các chức năng.</p>}
      </Layout.Content>
    </Layout>
  </Layout>;
}

function Root() {
  const [session, setSession] = useState<Session | null>(sessionFromStorage);
  function saveSession(value: Session | null) {
    queryClient.clear();
    if (value) sessionStorage.setItem(sessionKey, JSON.stringify(value));
    else sessionStorage.removeItem(sessionKey);
    setSession(value);
  }
  return <ConfigProvider virtual={false} theme={{
    algorithm: theme.defaultAlgorithm,
    token: { colorPrimary: '#176a59', colorInfo: '#176a59', borderRadius: 8, fontFamily: 'Inter, system-ui, sans-serif' },
    components: { Layout: { siderBg: '#123632', bodyBg: '#f2f5f4' }, Menu: { darkItemBg: '#123632', darkItemSelectedBg: '#1f7060' } },
  }}>
    <AntApp><QueryClientProvider client={queryClient}>
      {session ? <Workspace session={session} signOut={() => saveSession(null)} /> : <Login onLogin={saveSession} />}
    </QueryClientProvider></AntApp>
  </ConfigProvider>;
}

createRoot(document.getElementById('root')!).render(<Root />);
