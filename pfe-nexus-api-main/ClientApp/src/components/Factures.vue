<template>
  <div class="factures-container">
    <h2>Mes Factures</h2>
    <div v-if="loading" class="loading">Chargement...</div>
    <div v-else-if="error" class="error">{{ error }}</div>
    <div v-else class="factures-list">
      <div v-for="facture in factures" :key="facture.factureId" class="facture-card">
        <div class="facture-header">
          <h3>Facture {{ facture.factureCode }}</h3>
          <span :class="['status', facture.isPaid ? 'paid' : 'pending']">
            {{ facture.isPaid ? 'Payée' : 'En attente' }}
          </span>
        </div>
        <div class="facture-details">
          <p>Date: {{ new Date(facture.generatedAt).toLocaleDateString() }}</p>
          <p>Montant: {{ facture.totalAmount.toFixed(2) }} €</p>
          <p>Entreprise: {{ facture.entrepriseName }}</p>
        </div>
        <div class="facture-actions">
          <button 
            v-if="facture.isPaid"
            @click="downloadFacture(facture)"
            class="btn-download"
          >
            Télécharger
          </button>
          <button 
            v-if="facture.isPaid"
            @click="viewFacture(facture)"
            class="btn-view"
          >
            Voir
          </button>
          <button 
            v-if="!facture.isPaid"
            @click="payFacture(facture)"
            class="btn-pay"
          >
            Payer
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, onMounted } from 'vue';

interface Facture {
  factureId: string;
  factureCode: string;
  generatedAt: string;
  totalAmount: number;
  isPaid: boolean;
  entrepriseName: string;
  pdfPath: string;
}

const factures = ref<Facture[]>([]);
const loading = ref(true);
const error = ref<string | null>(null);

const fetchFactures = async () => {
  try {
    const response = await fetch('http://localhost:5050/api/facture/client', {
      headers: {
        'X-API-KEY': localStorage.getItem('apiKey') || ''
      }
    });

    if (!response.ok) throw new Error('Failed to fetch invoices');
    
    factures.value = await response.json();
  } catch (err) {
    error.value = 'Erreur lors du chargement des factures';
    console.error('Error fetching invoices:', err);
  } finally {
    loading.value = false;
  }
};

const downloadFacture = async (facture: Facture) => {
  try {
    const response = await fetch(`http://localhost:5050/api/facture/download/${facture.factureId}`, {
      headers: {
        'X-API-KEY': localStorage.getItem('apiKey') || ''
      }
    });

    if (!response.ok) throw new Error("Échec du téléchargement");

    const blob = await response.blob();

    // Extract filename from Content-Disposition header
    let filename = `${facture.factureCode}.pdf`;
    const contentDisposition = response.headers.get('Content-Disposition');

    if (contentDisposition) {
      const match = contentDisposition.match(/filename="?([^"]+)"?/);
      if (match?.[1]) filename = match[1];
    }

    const url = window.URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = filename;
    link.click();
    window.URL.revokeObjectURL(url);
  } catch (error) {
    console.error("Download failed:", error);
    alert("Erreur lors du téléchargement de la facture.");
  }
};

const viewFacture = async (facture: Facture) => {
  try {
    const response = await fetch(`http://localhost:5050/api/facture/download/${facture.factureId}`, {
      headers: {
        'X-API-KEY': localStorage.getItem('apiKey') || ''
      }
    });

    if (!response.ok) throw new Error("Échec du chargement du PDF");

    const blob = await response.blob();
    const file = new Blob([blob], { type: 'application/pdf' });

    const url = window.URL.createObjectURL(file);
    window.open(url, '_blank');

    setTimeout(() => window.URL.revokeObjectURL(url), 5000);
  } catch (error) {
    console.error("View PDF failed:", error);
    alert("Impossible d'afficher la facture.");
  }
};

const payFacture = async (facture: Facture) => {
  try {
    const response = await fetch(`http://localhost:5050/api/facture/${facture.factureId}/pay`, {
      method: 'PATCH',
      headers: {
        'Content-Type': 'application/json',
        'X-API-KEY': localStorage.getItem('apiKey') || ''
      },
      body: JSON.stringify({
        paymentMethod: 'Carte bancaire' // You might want to let the user choose the payment method
      })
    });

    if (!response.ok) throw new Error("Échec du paiement");

    // Refresh the factures list
    await fetchFactures();
  } catch (error) {
    console.error("Payment failed:", error);
    alert("Erreur lors du paiement de la facture.");
  }
};

onMounted(() => {
  fetchFactures();
});
</script>

<style scoped>
.factures-container {
  padding: 20px;
  max-width: 1200px;
  margin: 0 auto;
}

.factures-list {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(300px, 1fr));
  gap: 20px;
  margin-top: 20px;
}

.facture-card {
  border: 1px solid #ddd;
  border-radius: 8px;
  padding: 15px;
  background: white;
  box-shadow: 0 2px 4px rgba(0,0,0,0.1);
}

.facture-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: 10px;
}

.status {
  padding: 4px 8px;
  border-radius: 4px;
  font-size: 0.9em;
}

.status.paid {
  background-color: #e6f4ea;
  color: #1e7e34;
}

.status.pending {
  background-color: #fff3cd;
  color: #856404;
}

.facture-details {
  margin: 10px 0;
  color: #666;
}

.facture-actions {
  display: flex;
  gap: 10px;
  margin-top: 15px;
}

button {
  padding: 8px 16px;
  border: none;
  border-radius: 4px;
  cursor: pointer;
  font-weight: 500;
  transition: background-color 0.2s;
}

.btn-download {
  background-color: #007bff;
  color: white;
}

.btn-view {
  background-color: #28a745;
  color: white;
}

.btn-pay {
  background-color: #ffc107;
  color: black;
}

button:hover {
  opacity: 0.9;
}

.loading {
  text-align: center;
  padding: 20px;
  font-size: 1.2em;
  color: #666;
}

.error {
  color: #dc3545;
  text-align: center;
  padding: 20px;
  background-color: #f8d7da;
  border-radius: 4px;
  margin: 20px 0;
}
</style> 