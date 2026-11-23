export interface PriceOptions {
  vatRate: number;
  roundingStep: number;
  currency: string;
}

/** Gross prices from net prices: adds the VAT and rounds to the currency's smallest step (5 cents in CHF). */
export class PriceCalculator {
  constructor(private readonly options: PriceOptions) {}

  gross(net: number): number {
    const withVat = net * (1 + this.options.vatRate);
    return Math.round(withVat / this.options.roundingStep) * this.options.roundingStep;
  }

  format(amount: number): string {
    return new Intl.NumberFormat('de-CH', { style: 'currency', currency: this.options.currency }).format(amount);
  }
}
