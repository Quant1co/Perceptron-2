using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NeuralNetwork1
{
    public partial class NeuralNetworksStand : Form
    {
        /// <summary>
        /// Генератор изображений (образов)
        /// </summary>
        private DatasetProcessor dataset = new DatasetProcessor();

        /// <summary>
        /// Текущая выбранная через селектор нейросеть
        /// </summary>
        public BaseNetwork Net
        {
            get
            {
                var selectedItem = (string)netTypeBox.SelectedItem;
                if (!networksCache.ContainsKey(selectedItem))
                    networksCache.Add(selectedItem, CreateNetwork(selectedItem));

                return networksCache[selectedItem];
            }
        }

        private readonly Dictionary<string, Func<int[], BaseNetwork>> networksFabric;
        private Dictionary<string, BaseNetwork> networksCache = new Dictionary<string, BaseNetwork>();

        // Константа для количества сенсоров (200 столбцов + 200 строк)
        private const int SensorCount = 400;

        /// <summary>
        /// Конструктор формы стенда для работы с сетями
        /// </summary>
        /// <param name="networksFabric">Словарь функций, создающих сети с заданной структурой</param>
        public NeuralNetworksStand(Dictionary<string, Func<int[], BaseNetwork>> networksFabric)
        {
            InitializeComponent();
            this.networksFabric = networksFabric;
            netTypeBox.Items.AddRange(this.networksFabric.Keys.Select(s => (object)s).ToArray());
            netTypeBox.SelectedIndex = 0;
            dataset.LetterCount = (int)classCounter.Value;
            button3_Click(this, null);
            pictureBox1.Image = Properties.Resources.Title;
        }

        public void UpdateLearningInfo(double progress, double error, TimeSpan elapsedTime)
        {
            if (progressBar1.InvokeRequired)
            {
                progressBar1.Invoke(new TrainProgressHandler(UpdateLearningInfo), progress, error, elapsedTime);
                return;
            }

            StatusLabel.Text = "Ошибка: " + error;
            int progressPercent = (int)Math.Round(progress * 100);
            progressPercent = Math.Min(100, Math.Max(0, progressPercent));
            elapsedTimeLabel.Text = "Затраченное время : " + elapsedTime.Duration().ToString(@"hh\:mm\:ss\:ff");
            progressBar1.Value = progressPercent;
        }


        private void pictureBox1_MouseClick(object sender, MouseEventArgs e)
        {
            var fullSample = dataset.getSample();

            Net.Predict(fullSample.Item1);

            label1.ForeColor = fullSample.Item1.Correct() ? Color.Green : Color.Red;

            label1.Text = "Распознано : " + DatasetProcessor.LetterTypeToString(fullSample.Item1.recognizedClass);

            pictureBox1.Image = fullSample.Item2;
            pictureBox1.Invalidate();
        }

        /// <summary>
        /// Блокировка/разблокировка элементов управления во время обучения/тестирования
        /// </summary>
        private void SetControlsEnabled(bool enabled)
        {
            groupBox1.Enabled = enabled;
            pictureBox1.Enabled = enabled;
            btnCamera.Enabled = enabled;
        }

        private async Task<double> train_networkAsync(int training_size, int epoches, double acceptable_error,
            bool parallel = true)
        {
            //  Выключаем всё ненужное
            label1.Text = "Загрузка датасета...";
            label1.ForeColor = Color.Orange;
            SetControlsEnabled(false);
            progressBar1.Value = 0;

            try
            {
                var curNet = Net;

                // Создание датасета и обучение выполняем в фоновом потоке
                double f = await Task.Run(() =>
                {
                    // Создаём обучающую выборку в фоновом потоке!
                    SamplesSet samples = dataset.getTrainDataset(training_size);

                    // Обучаем сеть
                    return curNet.TrainOnDataSet(samples, epoches, acceptable_error, parallel);
                });

                label1.Text = "Щелкните на картинку для теста нового образа";
                label1.ForeColor = Color.Green;
                SetControlsEnabled(true);
                StatusLabel.Text = "Ошибка: " + f;
                StatusLabel.ForeColor = Color.Green;
                return f;
            }
            catch (Exception e)
            {
                label1.Text = $"Исключение: {e.Message}";
                label1.ForeColor = Color.Red;
                SetControlsEnabled(true);
            }

            return 0;
        }

        /// <summary>
        /// Асинхронное тестирование сети
        /// </summary>
        private async Task TestNetworkAsync()
        {
            // Блокируем элементы управления
            label1.Text = "Загрузка тестовой выборки...";
            label1.ForeColor = Color.Orange;
            SetControlsEnabled(false);
            StatusLabel.Text = "Тестирование...";
            StatusLabel.ForeColor = Color.Orange;
            progressBar1.Value = 0;

            try
            {
                int testSize = (int)TrainingSizeCounter.Value;
                var curNet = Net;
                int letterCount = dataset.LetterCount;

                // Создаём тестовую выборку и тестируем асинхронно
                double accuracy = await Task.Run(() =>
                {
                    // Создание датасета тоже в фоновом потоке!
                    SamplesSet samples = dataset.getTestDataset(testSize);
                    return samples.TestNeuralNetwork(curNet);
                });

                // Обновляем UI
                progressBar1.Value = 100;
                StatusLabel.Text = $"Точность на тестовой выборке : {accuracy * 100,5:F2}%";
                StatusLabel.ForeColor = accuracy * 100 >= AccuracyCounter.Value ? Color.Green : Color.Red;
                label1.Text = "Тестирование завершено";
                label1.ForeColor = Color.Green;
            }
            catch (Exception ex)
            {
                label1.Text = $"Ошибка: {ex.Message}";
                label1.ForeColor = Color.Red;
                StatusLabel.Text = "Ошибка тестирования";
                StatusLabel.ForeColor = Color.Red;
            }
            finally
            {
                // Разблокируем элементы управления
                SetControlsEnabled(true);
            }
        }

        private void button1_Click(object sender, EventArgs e)
        {
            // Запускаем асинхронное обучение (не ждём завершения)
            _ = train_networkAsync((int)TrainingSizeCounter.Value, (int)EpochesCounter.Value,
                (100 - AccuracyCounter.Value) / 100.0, parallelCheckBox.Checked);
        }

        private void button2_Click(object sender, EventArgs e)
        {
            // Запускаем асинхронное тестирование (не ждём завершения)
            _ = TestNetworkAsync();
        }

        private void button3_Click(object sender, EventArgs e)
        {
            //  Проверяем корректность задания структуры сети
            int[] structure = CurrentNetworkStructure();

            // Исправлено: проверяем на 400 сенсоров вместо 200
            if (structure.Length < 2 || structure[0] != SensorCount ||
                structure[structure.Length - 1] != dataset.LetterCount)
            {
                MessageBox.Show(
                    $"В сети должно быть более двух слоёв, первый слой должен содержать {SensorCount} нейронов, последний - {dataset.LetterCount}",
                    "Ошибка", MessageBoxButtons.OK);
                return;
            }

            // Чистим старые подписки сетей
            foreach (var network in networksCache.Values)
                network.TrainProgress -= UpdateLearningInfo;
            // Пересоздаём все сети с новой структурой
            networksCache = networksCache.ToDictionary(oldNet => oldNet.Key, oldNet => CreateNetwork(oldNet.Key));
        }

        private int[] CurrentNetworkStructure()
        {
            return netStructureBox.Text.Split(';').Select(int.Parse).ToArray();
        }

        private void classCounter_ValueChanged(object sender, EventArgs e)
        {
            dataset.LetterCount = (int)classCounter.Value;
            var vals = netStructureBox.Text.Split(';');
            if (!int.TryParse(vals.Last(), out _)) return;
            vals[vals.Length - 1] = classCounter.Value.ToString();
            netStructureBox.Text = vals.Aggregate((partialPhrase, word) => $"{partialPhrase};{word}");
        }

        private BaseNetwork CreateNetwork(string networkName)
        {
            var network = networksFabric[networkName](CurrentNetworkStructure());
            network.TrainProgress += UpdateLearningInfo;
            return network;
        }

        private void recreateNetButton_MouseEnter(object sender, EventArgs e)
        {
            infoStatusLabel.Text = "Заново пересоздаёт сеть с указанными параметрами";
        }

        private void netTrainButton_MouseEnter(object sender, EventArgs e)
        {
            infoStatusLabel.Text = "Обучить нейросеть с указанными параметрами";
        }

        private void testNetButton_MouseEnter(object sender, EventArgs e)
        {
            infoStatusLabel.Text = "Тестировать нейросеть на тестовой выборке такого же размера";
        }

        private void btnCamera_Click(object sender, EventArgs e)
        {
            var form = new Camera(Net, dataset);
            form.Show();
        }
    }
}