export type Line = { id: number; name: string };
export type Order = {
  id: number; code: string; productId: number; productName: string; lineId: number;
  lineName: string; quantity: number; dueDate: string; status: string;
};
export type OrderProgress = {
  finishedQuantity: number; completionPercentage: number; atRisk: boolean;
  percentageByOperation: Record<string, number>;
};
export type RouteStep = { id: number; sequence: number; name: string; samMinutes: number; pieceRate: number };
export type Bundle = { id: number; qrCode: string; number: number; quantity: number };
export type BundleLookup = {
  bundleId: number; workOrderId: number; lineId: number; number: number; quantity: number;
};
export type Worker = { id: number; code: string; name: string };
export type Defect = { defectCode: string; quantity: number };
export type Output = {
  id: number; bundleId: number; operationId: number; workerId: number; goodQuantity: number;
  defectQuantity: number; workDate: string; rowVersion: string; defects?: Defect[];
};
export type Material = { id: number; code: string; name: string; unit: string; onHand: number };
export type Issue = { id: number; workOrderId: number; materialId: number; quantity: number; status: string };
export type Period = { id: number; fromDate: string; toDate: string; lockedAt: string | null };
export type Payslip = {
  periodId: number; workerId: number; total: number;
  lines: Array<{ entryId: number; bundleQrCode: string; operationName: string; workDate: string;
    goodQuantity: number; pieceRate: number; amount: number; adjustsEntryId: number | null }>;
};
export type OverviewDay = {
  lineId: number; date: string; finishedQuantity: number; goodQuantity: number; defectQuantity: number; efficiency: number | null;
};
export type OverviewOrder = {
  id: number; code: string; productName: string; lineName: string; quantity: number; finishedQuantity: number;
  dueDate: string; dailyPace: number; requiredPace: number; status: string;
};
export type OverviewReport = {
  date: string; lines: Line[]; days: OverviewDay[]; orders: OverviewOrder[];
  defects: Array<{ defectCode: string; quantity: number; cumulativePercent: number }>;
  activity: Array<{ id: number; recordedAt: string; lineName: string; orderCode: string; operationName: string;
    workerName: string; goodQuantity: number; defectQuantity: number }>;
};
