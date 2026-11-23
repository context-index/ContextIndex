import { PriceCalculator } from './price-calculator';

const chf = () => new PriceCalculator({ vatRate: 0.081, roundingStep: 0.05, currency: 'CHF' });

describe('PriceCalculator', () => {
  it('PriceCalculator adds the VAT', () => expect(chf().gross(10)).toBe(10.8));
  it('PriceCalculator rounds to 5 cents', () => expect(chf().gross(9.99)).toBe(10.8));
  it('PriceCalculator formats CHF', () => expect(chf().format(10.8)).toContain('10.80'));
});
