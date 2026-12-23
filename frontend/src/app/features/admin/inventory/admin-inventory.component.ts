import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { DrugDto, InventoryDto, SupplierDto } from '../../../core/models/drug.model';
import { DrugService } from '../../../core/services/drug.service';
import { InventoryService } from '../../../core/services/inventory.service';
import { SupplierService } from '../../../core/services/supplier.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';

@Component({
  selector: 'app-admin-inventory',
  standalone: true,
  imports: [ReactiveFormsModule, CurrencyPipe, DatePipe],
  templateUrl: './admin-inventory.component.html',
})
export class AdminInventoryComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly inventoryService = inject(InventoryService);
  private readonly supplierService = inject(SupplierService);
  private readonly drugService = inject(DrugService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly modalOpen = signal(false);
  readonly formError = signal<string | null>(null);
  readonly records = signal<InventoryDto[]>([]);
  readonly suppliers = signal<SupplierDto[]>([]);
  readonly drugs = signal<DrugDto[]>([]);

  readonly form = this.fb.nonNullable.group({
    supplierId: [0, [Validators.required, Validators.min(1)]],
    drugId: [0, [Validators.required, Validators.min(1)]],
    purchasePrice: [1, [Validators.required, Validators.min(0.01)]],
    quantitySupplied: [10, [Validators.required, Validators.min(1)]],
    supplyDate: [''],
  });

  ngOnInit(): void {
    this.loadData();
  }

  loadData(): void {
    this.loading.set(true);
    forkJoin({
      records: this.inventoryService.getAll(),
      suppliers: this.supplierService.getAll(),
      drugs: this.drugService.getAll(),
    }).subscribe({
      next: ({ records, suppliers, drugs }) => {
        this.records.set(records);
        this.suppliers.set(suppliers);
        this.drugs.set(drugs);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load inventory data.'));
      },
    });
  }

  openInwardModal(): void {
    this.formError.set(null);
    this.form.reset({
      supplierId: 0,
      drugId: 0,
      purchasePrice: 1,
      quantitySupplied: 10,
      supplyDate: '',
    });
    this.modalOpen.set(true);
  }

  submitInward(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Please select a supplier, drug, valid price, and quantity.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    const raw = this.form.getRawValue();
    const dto = {
      supplierId: raw.supplierId,
      drugId: raw.drugId,
      purchasePrice: raw.purchasePrice,
      quantitySupplied: raw.quantitySupplied,
      supplyDate: raw.supplyDate ? raw.supplyDate : undefined,
    };

    this.inventoryService.addInward(dto).subscribe({
      next: () => {
        this.saving.set(false);
        this.modalOpen.set(false);
        this.toast.success('Stock inward recorded successfully.');
        this.loadData();
      },
      error: (err) => {
        this.saving.set(false);
        this.formError.set(extractApiError(err, 'Failed to record stock inward.'));
      },
    });
  }
}
